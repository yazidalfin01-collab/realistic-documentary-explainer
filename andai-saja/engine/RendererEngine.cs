using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AndaiSajaEngine
{
    public class DialogCue
    {
        public string Speaker;
        public bool IsVo;
        public double Start;
        public double End;
        public int[] Envelope; // 60Hz 0..100
    }

    public class ShotSpec
    {
        public string Id;
        public string Scene;
        public double Duration;
        public string Watermark;
        public List<DialogCue> Cues;
    }

    public class CharPose
    {
        public float X;
        public float Y;
        public float Scale = 1.0f;
        public float Facing = 1.0f; // 1 = right, -1 = left
        public float TorsoTilt = 0f;
        public float HeadTilt = 0f;
        public float LeftArmUpper = 18f;
        public float LeftArmLower = 10f;
        public float RightArmUpper = -18f;
        public float RightArmLower = -10f;
        public float WalkPhase = 0f;
        public float WalkAmp = 0f;
        public bool Seated = false;
        public bool CrossLegged = false;
        public float MouthOpen = 0f;
        public float Blink = 0f;
        public int BrowMood = 0; // 0=neutral, 1=happy, 2=worried/sad, 3=flat/guarded
        public string Prop = ""; // "camera_low", "camera_eye", "battery", "bouquet", "ukulele", "pencil", "phone", "icedtea"
        public float PropT = 0f;
    }

    public static class MathEx
    {
        public static float Clamp(float v, float lo, float hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        public static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp((x - edge0) / (edge1 - edge0 + 1e-6f), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        public static float EaseInOutCubic(float t)
        {
            t = Clamp(t, 0f, 1f);
            if (t < 0.5f) return 4f * t * t * t;
            float f = -2f * t + 2f;
            return 1f - (f * f * f) / 2f;
        }

        public static Color LerpColor(Color a, Color b, float t)
        {
            t = Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t)
            );
        }

        public static float BlinkCycle(float t, float offset, float period)
        {
            float p = (t + offset) % period;
            if (p < 0.07f) return p / 0.07f;
            if (p < 0.14f) return 1f - (p - 0.07f) / 0.07f;
            return 0f;
        }
    }

    public class Renderer
    {
        private readonly int _w = 1920;
        private readonly int _h = 1080;
        private readonly byte[] _grainPattern;

        public Renderer()
        {
            // Precompute lightweight deterministic paper-grain texture (256x256)
            _grainPattern = new byte[256 * 256];
            Random rng = new Random(20260124);
            for (int i = 0; i < _grainPattern.Length; i++)
            {
                _grainPattern[i] = (byte)rng.Next(0, 256);
            }
        }

        public double BenchmarkFps(int frames)
        {
            ShotSpec dummy = new ShotSpec();
            dummy.Id = "bench";
            dummy.Scene = "AD3_TAMAN_GALIH";
            dummy.Duration = 4.0;
            dummy.Watermark = "DEVA LAZZIALE";
            dummy.Cues = new List<DialogCue>();

            Stopwatch sw = Stopwatch.StartNew();
            byte[][] bufs = new byte[frames][];
            Parallel.For(0, frames, delegate(int f)
            {
                bufs[f] = RenderFrameBytes(dummy, f / 30.0, f);
            });
            sw.Stop();
            double sec = Math.Max(0.001, sw.Elapsed.TotalSeconds);
            return frames / sec;
        }

        public int RenderShotToFfmpeg(
            ShotSpec shot,
            int fps,
            string ffmpegPath,
            string tempVideoOnlyPath,
            Action<int, int> onProgress)
        {
            int totalFrames = Math.Max(1, (int)Math.Round(shot.Duration * fps));
            int batchSize = Math.Max(4, Math.Min(16, Environment.ProcessorCount * 2));

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = ffmpegPath;
            psi.Arguments = string.Format(
                "-y -f rawvideo -pix_fmt bgra -s {0}x{1} -r {2} -i - -c:v libx264 -preset fast -crf 19 -pix_fmt yuv420p -movflags +faststart \"{3}\"",
                _w, _h, fps, tempVideoOnlyPath);
            psi.UseShellExecute = false;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;

            using (Process proc = Process.Start(psi))
            {
                // Drain stderr asynchronously so FFmpeg never deadlocks
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { };
                proc.BeginErrorReadLine();

                Stream stdin = proc.StandardInput.BaseStream;
                int rendered = 0;

                while (rendered < totalFrames)
                {
                    int count = Math.Min(batchSize, totalFrames - rendered);
                    byte[][] batch = new byte[count][];
                    int startIdx = rendered;

                    Parallel.For(0, count, delegate(int k)
                    {
                        int frameIdx = startIdx + k;
                        double t = frameIdx / (double)fps;
                        batch[k] = RenderFrameBytes(shot, t, frameIdx);
                    });

                    for (int k = 0; k < count; k++)
                    {
                        stdin.Write(batch[k], 0, batch[k].Length);
                    }

                    rendered += count;
                    if (onProgress != null)
                    {
                        onProgress(rendered, totalFrames);
                    }
                }

                stdin.Flush();
                stdin.Close();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        private float GetSpeakerMouth(ShotSpec shot, string speaker, double t)
        {
            if (shot.Cues == null) return 0f;
            for (int i = 0; i < shot.Cues.Count; i++)
            {
                DialogCue c = shot.Cues[i];
                if (c.IsVo) continue; // V.O. NEVER moves mouth!
                if (!string.Equals(c.Speaker, speaker, StringComparison.OrdinalIgnoreCase)) continue;
                if (t >= c.Start && t <= c.End)
                {
                    if (c.Envelope == null || c.Envelope.Length == 0) return 0.35f;
                    double rel = t - c.Start;
                    double pos = rel * 60.0;
                    int idx0 = (int)Math.Floor(pos);
                    int idx1 = idx0 + 1;
                    float frac = (float)(pos - idx0);
                    if (idx0 < 0) idx0 = 0;
                    if (idx0 >= c.Envelope.Length) idx0 = c.Envelope.Length - 1;
                    if (idx1 >= c.Envelope.Length) idx1 = c.Envelope.Length - 1;
                    float v = MathEx.Lerp(c.Envelope[idx0], c.Envelope[idx1], frac) / 100.0f;
                    return MathEx.Clamp(v, 0f, 1f);
                }
            }
            return 0f;
        }

        private bool IsSpeakerActive(ShotSpec shot, string speaker, double t)
        {
            if (shot.Cues == null) return false;
            for (int i = 0; i < shot.Cues.Count; i++)
            {
                DialogCue c = shot.Cues[i];
                if (c.IsVo) continue;
                if (string.Equals(c.Speaker, speaker, StringComparison.OrdinalIgnoreCase) && t >= c.Start && t <= c.End)
                {
                    return true;
                }
            }
            return false;
        }

        private byte[] RenderFrameBytes(ShotSpec shot, double t, int frameIdx)
        {
            using (Bitmap bmp = new Bitmap(_w, _h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    DrawScene(g, shot, (float)t, (float)shot.Duration);
                    DrawWatermark(g, shot.Watermark);
                }

                // Extract BGRA bytes + apply subtle organic paper-grain texture
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, _w, _h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int byteCount = Math.Abs(bd.Stride) * _h;
                byte[] pixels = new byte[byteCount];
                Marshal.Copy(bd.Scan0, pixels, 0, byteCount);
                bmp.UnlockBits(bd);

                if (shot.Scene != "SUPER_6Y")
                {
                    ApplySubtlePaperGrain(pixels, _w, _h, 7);
                }
                return pixels;
            }
        }

        private void ApplySubtlePaperGrain(byte[] pixels, int w, int h, int strength)
        {
            // Fast subtle warm paper-grain pass
            int stride = w * 4;
            for (int y = 0; y < h; y += 2)
            {
                int gy = (y & 255) << 8;
                int row = y * stride;
                for (int x = 0; x < w; x += 2)
                {
                    int n = (_grainPattern[gy | (x & 255)] - 128) * strength >> 7;
                    int idx = row + (x << 2);
                    int b = pixels[idx] + n;
                    int g = pixels[idx + 1] + n;
                    int r = pixels[idx + 2] + n;
                    pixels[idx] = (byte)(b < 0 ? 0 : (b > 255 ? 255 : b));
                    pixels[idx + 1] = (byte)(g < 0 ? 0 : (g > 255 ? 255 : g));
                    pixels[idx + 2] = (byte)(r < 0 ? 0 : (r > 255 ? 255 : r));
                }
            }
        }

        private void DrawScene(Graphics g, ShotSpec shot, float t, float dur)
        {
            float p = MathEx.Clamp(t / Math.Max(0.01f, dur), 0f, 1f);
            string sc = shot.Scene;

            if (sc == "TITLE")
            {
                DrawTitleCard(g, t, dur);
            }
            else if (sc == "AD1_PELAMINAN")
            {
                DrawAd1Pelaminan(g, shot, t, dur, p);
            }
            else if (sc == "AD1_LCD")
            {
                DrawAd1LcdKlik(g, shot, t, dur, p);
            }
            else if (sc == "AD1_MAYA")
            {
                DrawAd1Maya(g, shot, t, dur, p);
            }
            else if (sc == "SUPER_6Y")
            {
                DrawSuperCard(g, t, dur, "ENAM TAHUN SEBELUM HARI ITU.");
            }
            else if (sc == "AD2_KOS_UKE" || sc == "AD2_KOS_CLOSE" || sc == "AD2_KOS_PENSIL" || sc == "AD2_KOS_PULANG")
            {
                DrawAd2Kos(g, shot, t, dur, p, sc);
            }
            else if (sc == "AD3_TAMAN_MASUK" || sc == "AD3_TAMAN_GALIH" || sc == "AD3_TAMAN_REVISI" || sc == "AD3_TAMAN_PERGI")
            {
                DrawAd3Taman(g, shot, t, dur, p, sc);
            }
            else if (sc == "CLOSING")
            {
                DrawClosingCard(g, t, dur);
            }
        }

        // ==================== CAMERA TRANSFORM HELPER ====================
        private void ApplyCamera(Graphics g, float zoom, float panX, float panY)
        {
            g.TranslateTransform(_w * 0.5f + panX, _h * 0.5f + panY);
            g.ScaleTransform(zoom, zoom);
            g.TranslateTransform(-_w * 0.5f, -_h * 0.5f);
        }

        // ==================== WATERMARK ====================
        private void DrawWatermark(Graphics g, string text)
        {
            if (string.IsNullOrEmpty(text)) text = "DEVA LAZZIALE";
            GraphicsState st = g.Save();
            g.ResetTransform();
            RectangleF pill = new RectangleF(_w - 250, 26, 214, 38);
            using (GraphicsPath gp = RoundedRect(pill, 19))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(205, 38, 44, 52)))
            using (Pen border = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f))
            {
                g.FillPath(bg, gp);
                g.DrawPath(border, gp);
            }
            using (Font f = new Font("Segoe UI", 13.5f, FontStyle.Bold))
            using (SolidBrush fg = new SolidBrush(Color.FromArgb(245, 248, 246, 240)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, f, fg, pill, sf);
            }
            g.Restore(st);
        }

        // ==================== TITLE & SUPER & CLOSING ====================
        private void DrawTitleCard(Graphics g, float t, float dur)
        {
            // Reference-inspired sage-teal & warm parchment park backdrop with gentle drift
            DrawParkBackdrop(g, t, 0.0f, 1.0f + 0.03f * (t / dur), 0f);
            float alpha = MathEx.SmoothStep(0.0f, 0.7f, t) * (1.0f - MathEx.SmoothStep(dur - 0.6f, dur, t));
            int aCard = (int)(225 * alpha);
            int aText = (int)(255 * alpha);

            RectangleF card = new RectangleF(320, 290, 1280, 390);
            using (GraphicsPath gp = RoundedRect(card, 24))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(aCard, 250, 246, 236)))
            using (Pen pen = new Pen(Color.FromArgb((int)(140 * alpha), 156, 178, 168), 2f))
            {
                g.FillPath(sb, gp);
                g.DrawPath(pen, gp);
            }

            // Badge
            RectangleF badge = new RectangleF(870, 268, 180, 42);
            using (GraphicsPath gp = RoundedRect(badge, 21))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(aText, 198, 108, 98)))
            {
                g.FillPath(sb, gp);
            }
            using (Font fb = new Font("Segoe UI", 13f, FontStyle.Bold))
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(aText, 255, 252, 245)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("DEMO ADEGAN 1–3", fb, wb, badge, sf);
            }

            using (Font ft = new Font("Georgia", 56f, FontStyle.Bold | FontStyle.Italic))
            using (Font fs = new Font("Georgia", 24f, FontStyle.Italic))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(aText, 38, 62, 60)))
            using (SolidBrush sub = new SolidBrush(Color.FromArgb((int)(205 * alpha), 92, 114, 108)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("ANDAI SAJA DULU AKU BICARA", ft, tb, new RectangleF(340, 340, 1240, 160), sf);
                g.DrawString("Sebuah cerita tentang kalimat yang tertunda", fs, sub, new RectangleF(340, 500, 1240, 70), sf);
            }
        }

        private void DrawSuperCard(Graphics g, float t, float dur, string title)
        {
            g.Clear(Color.FromArgb(255, 16, 18, 22));
            float alpha = MathEx.SmoothStep(0.15f, 0.75f, t) * (1.0f - MathEx.SmoothStep(dur - 0.55f, dur, t));
            int a = (int)(255 * alpha);
            using (Font ft = new Font("Georgia", 40f, FontStyle.Regular))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(a, 244, 238, 224)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(title, ft, sb, new RectangleF(120, 440, 1680, 200), sf);
            }
            // Subtle thin cream rule
            using (Pen p = new Pen(Color.FromArgb((int)(120 * alpha), 214, 196, 168), 2f))
            {
                float hw = 240f * MathEx.SmoothStep(0.15f, 0.85f, t);
                g.DrawLine(p, _w * 0.5f - hw, 600, _w * 0.5f + hw, 600);
            }
        }

        private void DrawClosingCard(Graphics g, float t, float dur)
        {
            DrawParkBackdrop(g, t + 25f, 0.88f, 1.02f, 0f);
            float alpha = MathEx.SmoothStep(0.0f, 0.7f, t) * (1.0f - MathEx.SmoothStep(dur - 0.7f, dur, t));
            int aCard = (int)(228 * alpha);
            int aText = (int)(255 * alpha);

            RectangleF card = new RectangleF(370, 310, 1180, 360);
            using (GraphicsPath gp = RoundedRect(card, 24))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(aCard, 250, 246, 236)))
            using (Pen pen = new Pen(Color.FromArgb((int)(130 * alpha), 156, 178, 168), 2f))
            {
                g.FillPath(sb, gp);
                g.DrawPath(pen, gp);
            }

            using (Font ft = new Font("Georgia", 46f, FontStyle.Bold | FontStyle.Italic))
            using (Font fs = new Font("Segoe UI", 20f, FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(aText, 40, 62, 60)))
            using (SolidBrush sub = new SolidBrush(Color.FromArgb((int)(210 * alpha), 110, 96, 86)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("Terima kasih sudah menonton", ft, tb, new RectangleF(390, 355, 1140, 120), sf);
                g.DrawString("ANDAI SAJA DULU AKU BICARA  •  DEMO ADEGAN 1–3", fs, sub, new RectangleF(390, 505, 1140, 60), sf);
            }

            RectangleF pill = new RectangleF(760, 575, 400, 52);
            using (GraphicsPath gp = RoundedRect(pill, 26))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(aText, 198, 98, 90)))
            {
                g.FillPath(sb, gp);
            }
            using (Font fp = new Font("Segoe UI", 16f, FontStyle.Bold))
            using (SolidBrush wp = new SolidBrush(Color.FromArgb(aText, 255, 252, 245)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("DEVA LAZZIALE", fp, wp, pill, sf);
            }
        }

        // ==================== SCENE 1: WEDDING RECEPTION ====================
        private void DrawWeddingHallBackdrop(Graphics g, float t)
        {
            // Warm cream-gold interior gradient
            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(0, 0, _w, _h),
                Color.FromArgb(255, 246, 238, 224),
                Color.FromArgb(255, 224, 206, 182),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, 0, 0, _w, _h);
            }

            // Tall arched reception windows in background
            for (int i = 0; i < 4; i++)
            {
                float wx = 180 + i * 440;
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(95, 255, 250, 236)))
                {
                    g.FillEllipse(wb, wx, 60, 220, 220);
                    g.FillRectangle(wb, wx, 170, 220, 520);
                }
            }

            // Warm golden spotlight cones from ceiling
            for (int s = 0; s < 3; s++)
            {
                float sx = 460 + s * 490;
                PointF[] cone = new PointF[] {
                    new PointF(sx - 35, 0),
                    new PointF(sx + 35, 0),
                    new PointF(sx + 280, 920),
                    new PointF(sx - 280, 920)
                };
                using (LinearGradientBrush lb = new LinearGradientBrush(
                    new PointF(sx, 0), new PointF(sx, 920),
                    Color.FromArgb(62, 255, 236, 186),
                    Color.FromArgb(0, 255, 236, 186)))
                {
                    g.FillPolygon(lb, cone);
                }
            }

            // Reception floor & pelaminan stage dais
            using (SolidBrush floor = new SolidBrush(Color.FromArgb(255, 198, 176, 150)))
            {
                g.FillRectangle(floor, 0, 790, _w, 290);
            }
            using (SolidBrush dais = new SolidBrush(Color.FromArgb(255, 236, 226, 210)))
            using (SolidBrush daisEdge = new SolidBrush(Color.FromArgb(255, 182, 160, 134)))
            {
                g.FillRectangle(dais, 660, 740, 920, 62);
                g.FillRectangle(daisEdge, 660, 792, 920, 18);
            }

            // Pelaminan floral arch (sage greenery + cream/blush flowers)
            using (Pen arch = new Pen(Color.FromArgb(255, 122, 152, 140), 34f))
            {
                g.DrawArc(arch, 810, 170, 620, 620, 180, 180);
            }
            using (SolidBrush leaf1 = new SolidBrush(Color.FromArgb(255, 96, 132, 122)))
            using (SolidBrush leaf2 = new SolidBrush(Color.FromArgb(255, 138, 170, 158)))
            using (SolidBrush flower = new SolidBrush(Color.FromArgb(255, 250, 236, 226)))
            using (SolidBrush blush = new SolidBrush(Color.FromArgb(255, 226, 174, 168)))
            {
                for (int k = 0; k < 15; k++)
                {
                    double ang = Math.PI + (Math.PI * k / 14.0);
                    float fx = 1120f + (float)Math.Cos(ang) * 310f;
                    float fy = 480f + (float)Math.Sin(ang) * 310f;
                    g.FillEllipse(k % 2 == 0 ? leaf1 : leaf2, fx - 38, fy - 28, 76, 56);
                    if (k % 2 == 0)
                    {
                        g.FillEllipse(flower, fx - 18, fy - 18, 36, 36);
                        g.FillEllipse(blush, fx - 8, fy - 8, 16, 16);
                    }
                }
            }

            // Soft bokeh fairy lights drifting gently
            for (int b = 0; b < 18; b++)
            {
                float bx = (110 * b + (float)Math.Sin(t * 0.4f + b) * 18f) % _w;
                float by = 120 + ((b * 97) % 520) + (float)Math.Cos(t * 0.5f + b * 0.7f) * 10f;
                float br = 12 + (b % 4) * 8;
                int ba = 35 + (int)(20 * Math.Sin(t * 1.4f + b));
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(ba, 255, 244, 210)))
                {
                    g.FillEllipse(sb, bx, by, br, br);
                }
            }
        }

        private void DrawAd1Pelaminan(Graphics g, ShotSpec shot, float t, float dur, float p)
        {
            GraphicsState st = g.Save();
            // Gentle slow dolly-in camera motion
            float zoom = MathEx.Lerp(1.00f, 1.09f, MathEx.EaseInOutCubic(p));
            float panX = MathEx.Lerp(0f, -45f, MathEx.EaseInOutCubic(p));
            ApplyCamera(g, zoom, panX, 0f);

            DrawWeddingHallBackdrop(g, t);

            // Background Tiara (white long-sleeve gown, neat bun) & Galih (suit, round glasses) on pelaminan
            CharPose tiara = new CharPose();
            tiara.X = 1045f;
            tiara.Y = 752f;
            tiara.Scale = 0.92f;
            tiara.Facing = 1f;
            tiara.HeadTilt = (float)Math.Sin(t * 1.3f) * 4f - 2f;
            tiara.TorsoTilt = (float)Math.Sin(t * 0.9f) * 1.2f;
            tiara.LeftArmUpper = 24f;
            tiara.RightArmUpper = -32f;
            tiara.BrowMood = 1; // happy
            tiara.Blink = MathEx.BlinkCycle(t, 0.8f, 3.8f);
            tiara.MouthOpen = 0f; // silent smile
            tiara.Prop = "bouquet";
            DrawCharacter(g, "TIARA_BRIDE", tiara, t);

            CharPose galih = new CharPose();
            galih.X = 1195f;
            galih.Y = 752f;
            galih.Scale = 0.96f;
            galih.Facing = -1f;
            // Galih leans slightly to adjust flower petal & whisper
            float lean = MathEx.SmoothStep(0.5f, 2.5f, t) * 7f;
            galih.TorsoTilt = -lean * 0.5f;
            galih.HeadTilt = -lean;
            galih.LeftArmUpper = 38f + (float)Math.Sin(t * 2.2f) * 5f;
            galih.RightArmUpper = -14f;
            galih.BrowMood = 1;
            galih.Blink = MathEx.BlinkCycle(t, 2.1f, 4.2f);
            galih.MouthOpen = 0f;
            DrawCharacter(g, "GALIH", galih, t);

            // Foreground left: Sena raising camera smoothly to his eye
            float raise = MathEx.SmoothStep(0.6f, 2.4f, t);
            CharPose sena = new CharPose();
            sena.X = 430f;
            sena.Y = 930f;
            sena.Scale = 1.22f;
            sena.Facing = 1f;
            sena.TorsoTilt = MathEx.Lerp(0f, 3f, raise);
            sena.HeadTilt = MathEx.Lerp(0f, 5f, raise);
            sena.RightArmUpper = MathEx.Lerp(-24f, -72f, raise);
            sena.RightArmLower = MathEx.Lerp(-12f, -45f, raise);
            sena.LeftArmUpper = MathEx.Lerp(22f, -55f, raise);
            sena.BrowMood = 2; // wistful
            sena.Blink = MathEx.BlinkCycle(t, 1.4f, 4.0f);
            sena.MouthOpen = 0f; // V.O. -> mouth stays closed!
            sena.Prop = "camera_eye";
            sena.PropT = raise;
            DrawCharacter(g, "SENA_WEDDING", sena, t);

            g.Restore(st);
        }

        private void DrawAd1LcdKlik(Graphics g, ShotSpec shot, float t, float dur, float p)
        {
            // Blurred warm hall background + crisp DSLR back LCD viewfinder showing Tiara & Galih + blinking red 1-bar battery
            DrawWeddingHallBackdrop(g, t);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(145, 22, 26, 30)))
            {
                g.FillRectangle(dim, 0, 0, _w, _h);
            }

            // Camera body frame centered
            float lowerDown = MathEx.SmoothStep(2.2f, 3.8f, t);
            float camOffsetY = lowerDown * 180f;

            RectangleF body = new RectangleF(340, 130 + camOffsetY, 1240, 800);
            using (GraphicsPath gp = RoundedRect(body, 42))
            using (SolidBrush cb = new SolidBrush(Color.FromArgb(255, 36, 40, 46)))
            using (Pen cp = new Pen(Color.FromArgb(255, 74, 80, 90), 4f))
            {
                g.FillPath(cb, gp);
                g.DrawPath(cp, gp);
            }

            // Top shutter button + Sena's index finger pressing at t=1.65s
            float press = MathEx.SmoothStep(1.50f, 1.65f, t) * (1f - MathEx.SmoothStep(1.75f, 2.0f, t));
            using (SolidBrush btn = new SolidBrush(Color.FromArgb(255, 165, 170, 178)))
            {
                g.FillRectangle(btn, 1320, 104 + camOffsetY + press * 12f, 88, 28);
            }
            // Finger resting on shutter
            using (SolidBrush skin = new SolidBrush(Color.FromArgb(255, 232, 194, 166)))
            {
                g.FillEllipse(skin, 1300, 40 + camOffsetY + press * 16f, 118, 72);
            }

            // LCD screen interior
            RectangleF lcd = new RectangleF(420, 210 + camOffsetY, 960, 620);
            g.SetClip(lcd);
            using (SolidBrush lcdBg = new SolidBrush(Color.FromArgb(255, 240, 230, 212)))
            {
                g.FillRectangle(lcdBg, lcd);
            }
            // Mini framed couple inside LCD
            CharPose tb = new CharPose();
            tb.X = 820f; tb.Y = 760f + camOffsetY; tb.Scale = 1.05f; tb.Facing = 1f; tb.BrowMood = 1; tb.Prop = "bouquet";
            DrawCharacter(g, "TIARA_BRIDE", tb, t);
            CharPose gb = new CharPose();
            gb.X = 990f; gb.Y = 760f + camOffsetY; gb.Scale = 1.08f; gb.Facing = -1f; gb.BrowMood = 1;
            DrawCharacter(g, "GALIH", gb, t);

            // Focus brackets on LCD
            using (Pen fp = new Pen(Color.FromArgb(190, 255, 255, 255), 2.5f))
            {
                g.DrawRectangle(fp, 740, 340 + camOffsetY, 310, 260);
            }

            // BLINKING RED 1-BAR BATTERY ICON (top-right of LCD)
            bool blinkOn = ((int)(t * 4.5f) % 2 == 0);
            RectangleF bat = new RectangleF(1240, 236 + camOffsetY, 108, 46);
            using (Pen bp = new Pen(Color.FromArgb(255, 230, 68, 62), 3.5f))
            {
                g.DrawRectangle(bp, bat.X, bat.Y, bat.Width, bat.Height);
                g.FillRectangle(new SolidBrush(Color.FromArgb(255, 230, 68, 62)), bat.Right, bat.Y + 13, 10, 20);
            }
            if (blinkOn)
            {
                using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 238, 60, 54)))
                {
                    g.FillRectangle(red, bat.X + 7, bat.Y + 7, 26, bat.Height - 14);
                }
            }

            // Shutter flash right at t=1.65s (KLIK)
            float flash = 0f;
            if (t >= 1.62f && t <= 1.92f)
            {
                flash = 1.0f - Math.Abs(t - 1.72f) / 0.20f;
                flash = MathEx.Clamp(flash, 0f, 1f);
            }
            if (flash > 0.01f)
            {
                using (SolidBrush fb = new SolidBrush(Color.FromArgb((int)(235 * flash), 255, 255, 255)))
                {
                    g.FillRectangle(fb, lcd);
                }
            }
            g.ResetClip();
        }

        private void DrawAd1Maya(Graphics g, ShotSpec shot, float t, float dur, float p)
        {
            GraphicsState st = g.Save();
            float zoom = MathEx.Lerp(1.02f, 1.06f, MathEx.EaseInOutCubic(p));
            ApplyCamera(g, zoom, 0f, 0f);

            DrawWeddingHallBackdrop(g, t);

            // Maya enters smoothly from left in first 1.2s
            float enter = MathEx.EaseInOutCubic(MathEx.Clamp(t / 1.2f, 0f, 1f));
            bool mayaSpeaking = IsSpeakerActive(shot, "MAYA", t);
            bool senaSpeaking = IsSpeakerActive(shot, "SENA", t);

            CharPose maya = new CharPose();
            maya.X = MathEx.Lerp(320f, 670f, enter);
            maya.Y = 895f;
            maya.Scale = 1.15f;
            maya.Facing = 1f;
            maya.WalkAmp = (1f - enter) * 1.0f;
            maya.WalkPhase = t * 7.5f;
            maya.HeadTilt = mayaSpeaking ? (float)Math.Sin(t * 4.5f) * 3.5f : 2f;
            maya.RightArmUpper = mayaSpeaking ? -34f + (float)Math.Sin(t * 5f) * 8f : -18f;
            maya.BrowMood = 0;
            maya.Blink = MathEx.BlinkCycle(t, 0.5f, 3.6f);
            maya.MouthOpen = GetSpeakerMouth(shot, "MAYA", t);
            DrawCharacter(g, "MAYA", maya, t);

            // Sena swaps battery calmly in latter half
            float swap = MathEx.SmoothStep(dur * 0.55f, dur * 0.85f, t);
            CharPose sena = new CharPose();
            sena.X = 1120f;
            sena.Y = 895f;
            sena.Scale = 1.18f;
            sena.Facing = -1f;
            sena.HeadTilt = senaSpeaking ? (float)Math.Sin(t * 3.8f) * 3f : MathEx.Lerp(2f, 8f, swap);
            sena.LeftArmUpper = MathEx.Lerp(26f, 44f, swap);
            sena.RightArmUpper = MathEx.Lerp(-26f, -48f, swap);
            sena.BrowMood = 0;
            sena.Blink = MathEx.BlinkCycle(t, 1.9f, 4.1f);
            sena.MouthOpen = GetSpeakerMouth(shot, "SENA", t);
            sena.Prop = swap > 0.3f ? "battery" : "camera_low";
            sena.PropT = swap;
            DrawCharacter(g, "SENA_WEDDING", sena, t);

            g.Restore(st);
        }

        // ==================== SCENE 2: KOS SENA (6 YEARS AGO) ====================
        private void DrawKosBackdrop(Graphics g, float t, bool doorOpen, bool pencilBroken)
        {
            // Cozy night room wall (warm sage-parchment tinted by amber desk lamp)
            using (LinearGradientBrush wall = new LinearGradientBrush(
                new Rectangle(0, 0, _w, 760),
                Color.FromArgb(255, 62, 68, 76),
                Color.FromArgb(255, 96, 92, 84),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(wall, 0, 0, _w, 760);
            }

            // Wooden floor & thin woven rug
            using (SolidBrush floor = new SolidBrush(Color.FromArgb(255, 114, 92, 74)))
            {
                g.FillRectangle(floor, 0, 740, _w, 340);
            }
            using (SolidBrush rug = new SolidBrush(Color.FromArgb(255, 176, 152, 126)))
            using (Pen rugEdge = new Pen(Color.FromArgb(255, 146, 122, 98), 4f))
            {
                g.FillRectangle(rug, 260, 790, 1180, 210);
                g.DrawRectangle(rugEdge, 260, 790, 1180, 210);
            }

            // Night window on left
            using (SolidBrush night = new SolidBrush(Color.FromArgb(255, 28, 36, 54)))
            using (Pen frame = new Pen(Color.FromArgb(255, 120, 100, 82), 12f))
            {
                g.FillRectangle(night, 120, 130, 280, 320);
                g.DrawRectangle(frame, 120, 130, 280, 320);
                g.DrawLine(frame, 260, 130, 260, 450);
                g.DrawLine(frame, 120, 290, 400, 290);
            }

            // Tilted sketch papers taped to wall
            float[] sx = new float[] { 520, 680, 840, 1010, 610 };
            float[] sy = new float[] { 150, 175, 140, 185, 310 };
            float[] sa = new float[] { -6f, 4f, -3f, 7f, -4f };
            for (int i = 0; i < sx.Length; i++)
            {
                GraphicsState ps = g.Save();
                g.TranslateTransform(sx[i], sy[i]);
                g.RotateTransform(sa[i]);
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(245, 244, 236, 220)))
                using (Pen sk = new Pen(Color.FromArgb(140, 88, 92, 96), 2f))
                {
                    g.FillRectangle(pb, 0, 0, 110, 140);
                    g.DrawEllipse(sk, 28, 26, 54, 54);
                    g.DrawLine(sk, 20, 102, 90, 102);
                    g.DrawLine(sk, 28, 118, 82, 118);
                }
                g.Restore(ps);
            }

            // Door on far right
            using (SolidBrush doorFrame = new SolidBrush(Color.FromArgb(255, 76, 58, 44)))
            using (SolidBrush doorLeaf = new SolidBrush(doorOpen ? Color.FromArgb(255, 42, 46, 54) : Color.FromArgb(255, 134, 104, 78)))
            {
                g.FillRectangle(doorFrame, 1520, 190, 260, 560);
                g.FillRectangle(doorLeaf, 1536, 206, 228, 544);
                if (!doorOpen)
                {
                    g.FillEllipse(new SolidBrush(Color.FromArgb(255, 212, 186, 126)), 1560, 480, 20, 20);
                }
            }

            // Warm amber desk lamp glow pool
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(180, 320, 960, 720);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(92, 255, 214, 132);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 214, 132) };
                    g.FillPath(pgb, gp);
                }
            }

            // Low folding desk on left with campus poster & lamp
            using (SolidBrush desk = new SolidBrush(Color.FromArgb(255, 162, 126, 92)))
            using (SolidBrush leg = new SolidBrush(Color.FromArgb(255, 112, 86, 62)))
            {
                g.FillRectangle(leg, 390, 750, 18, 120);
                g.FillRectangle(leg, 760, 750, 18, 120);
                g.FillRectangle(desk, 355, 725, 455, 32);
            }
            // Poster paper on desk
            using (SolidBrush paper = new SolidBrush(Color.FromArgb(255, 250, 246, 236)))
            {
                g.FillRectangle(paper, 445, 706, 260, 22);
                if (pencilBroken)
                {
                    // Dark graphite slash & snapped tip
                    using (Pen slash = new Pen(Color.FromArgb(230, 34, 34, 38), 3.5f))
                    {
                        g.DrawLine(slash, 540, 710, 640, 724);
                    }
                }
            }
            // Desk lamp
            using (Pen lampStem = new Pen(Color.FromArgb(255, 58, 64, 72), 8f))
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(255, 216, 164, 86)))
            {
                g.DrawLine(lampStem, 395, 725, 380, 610);
                g.DrawLine(lampStem, 380, 610, 440, 585);
                g.FillPie(shade, 412, 565, 72, 56, 180, 180);
            }
        }

        private void DrawAd2Kos(Graphics g, ShotSpec shot, float t, float dur, float p, string sc)
        {
            GraphicsState st = g.Save();
            float zoom = 1.0f;
            float panX = 0f;
            if (sc == "AD2_KOS_UKE")
            {
                zoom = MathEx.Lerp(1.00f, 1.05f, MathEx.EaseInOutCubic(p));
            }
            else if (sc == "AD2_KOS_CLOSE")
            {
                zoom = MathEx.Lerp(1.08f, 1.16f, MathEx.EaseInOutCubic(p));
                panX = -35f;
            }
            else if (sc == "AD2_KOS_PENSIL")
            {
                zoom = MathEx.Lerp(1.12f, 1.18f, MathEx.EaseInOutCubic(p));
                panX = 40f;
            }
            else if (sc == "AD2_KOS_PULANG")
            {
                zoom = MathEx.Lerp(1.03f, 1.00f, MathEx.EaseInOutCubic(p));
                panX = MathEx.Lerp(-20f, 35f, MathEx.EaseInOutCubic(p));
            }
            ApplyCamera(g, zoom, panX, 0f);

            bool broken = (sc == "AD2_KOS_PENSIL" && t > dur - 1.35f) || (sc == "AD2_KOS_PULANG");
            bool doorOpen = (sc == "AD2_KOS_PULANG" && t > dur - 2.3f && t < dur - 1.2f);
            DrawKosBackdrop(g, t, doorOpen, broken);

            bool senaSpeaking = IsSpeakerActive(shot, "SENA", t);
            bool tiaraSpeaking = IsSpeakerActive(shot, "TIARA", t);

            // SENA (23) seated at folding desk
            CharPose sena = new CharPose();
            sena.X = 590f;
            sena.Y = 850f;
            sena.Scale = 1.08f;
            sena.Facing = 1f;
            sena.CrossLegged = true;
            sena.TorsoTilt = (sc == "AD2_KOS_PENSIL") ? 10f : (float)Math.Sin(t * 1.1f) * 2f + 4f;
            sena.HeadTilt = (sc == "AD2_KOS_PENSIL" || (sc == "AD2_KOS_PULANG" && t > dur - 1.5f)) ? 14f : (senaSpeaking ? (float)Math.Sin(t * 4f) * 3f : 2f);
            sena.RightArmUpper = (sc == "AD2_KOS_UKE") ? -32f + (float)Math.Sin(t * 6.5f) * 7f : -28f;
            sena.BrowMood = (sc == "AD2_KOS_PENSIL" || (sc == "AD2_KOS_PULANG" && t > dur - 1.6f)) ? 2 : 0;
            sena.Blink = MathEx.BlinkCycle(t, 1.1f, 3.9f);
            sena.MouthOpen = GetSpeakerMouth(shot, "SENA", t);
            sena.Prop = "pencil";
            DrawCharacter(g, "SENA_YOUNG", sena, t);

            // TIARA (22) on rug with ukulele -> phone -> stands and exits in AD2_KOS_PULANG
            if (!(sc == "AD2_KOS_PULANG" && t > dur - 1.4f))
            {
                CharPose tiara = new CharPose();
                tiara.Scale = 1.06f;
                tiara.Facing = -1f;
                tiara.Blink = MathEx.BlinkCycle(t, 0.4f, 3.4f);
                tiara.MouthOpen = GetSpeakerMouth(shot, "TIARA", t);

                if (sc == "AD2_KOS_UKE" || sc == "AD2_KOS_CLOSE")
                {
                    tiara.X = 1120f;
                    tiara.Y = 860f;
                    tiara.CrossLegged = true;
                    tiara.TorsoTilt = (float)Math.Sin(t * 1.6f) * 2.5f;
                    tiara.HeadTilt = tiaraSpeaking ? (float)Math.Sin(t * 4.8f) * 4f : (float)Math.Sin(t * 2.0f) * 3f;
                    tiara.RightArmUpper = -38f + (float)Math.Sin(t * 8.0f) * 10f; // strumming ukulele!
                    tiara.LeftArmUpper = 30f;
                    tiara.BrowMood = 1;
                    tiara.Prop = "ukulele";
                }
                else if (sc == "AD2_KOS_PENSIL")
                {
                    tiara.X = 1140f;
                    tiara.Y = 860f;
                    tiara.CrossLegged = true;
                    tiara.HeadTilt = -5f;
                    tiara.RightArmUpper = -78f; // holding phone to ear
                    tiara.RightArmLower = -40f;
                    tiara.BrowMood = 0;
                    tiara.Prop = "phone";
                }
                else // AD2_KOS_PULANG
                {
                    float walkOut = MathEx.SmoothStep(dur * 0.45f, dur - 1.45f, t);
                    tiara.X = MathEx.Lerp(1160f, 1590f, walkOut);
                    tiara.Y = 855f;
                    tiara.Facing = walkOut > 0.75f ? -1f : 1f; // turns back briefly to wave!
                    tiara.WalkAmp = (walkOut > 0.02f && walkOut < 0.75f) ? 1.0f : 0f;
                    tiara.WalkPhase = t * 7.2f;
                    tiara.RightArmUpper = walkOut > 0.72f ? -115f + (float)Math.Sin(t * 12f) * 14f : -20f;
                    tiara.BrowMood = 1;
                }
                DrawCharacter(g, "TIARA_CASUAL", tiara, t);
            }

            // Phone glowing on rug at end of AD2_KOS_CLOSE
            if (sc == "AD2_KOS_CLOSE" && t > dur - 1.0f)
            {
                float vib = (float)Math.Sin(t * 45f) * 3f;
                using (SolidBrush ph = new SolidBrush(Color.FromArgb(255, 224, 244, 255)))
                using (Pen pb = new Pen(Color.FromArgb(255, 40, 46, 56), 3f))
                {
                    g.FillRectangle(ph, 955 + vib, 875, 46, 22);
                    g.DrawRectangle(pb, 955 + vib, 875, 46, 22);
                }
            }

            g.Restore(st);
        }

        // ==================== SCENE 3: PARK BENCH (3 YEARS AGO) ====================
        private void DrawParkBackdrop(Graphics g, float t, float dusk, float zoom, float panX)
        {
            GraphicsState st = g.Save();
            ApplyCamera(g, zoom, panX, 0f);

            // Sky transitions smoothly from warm reference parchment cream -> sunset apricot/rose dusk
            Color skyTop = MathEx.LerpColor(Color.FromArgb(255, 240, 236, 224), Color.FromArgb(255, 198, 146, 144), dusk);
            Color skyBot = MathEx.LerpColor(Color.FromArgb(255, 224, 228, 218), Color.FromArgb(255, 236, 192, 162), dusk);
            using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, _w, 720), skyTop, skyBot, LinearGradientMode.Vertical))
            {
                g.FillRectangle(sky, 0, 0, _w, 720);
            }

            // Soft clouds drifting gently
            Color cloudCol = MathEx.LerpColor(Color.FromArgb(215, 252, 249, 242), Color.FromArgb(190, 242, 212, 196), dusk);
            using (SolidBrush cb = new SolidBrush(cloudCol))
            {
                for (int c = 0; c < 4; c++)
                {
                    float cx = ((c * 520 + t * 8f) % (_w + 300)) - 150f;
                    float cy = 110 + (c % 2) * 55;
                    g.FillEllipse(cb, cx, cy, 170, 74);
                    g.FillEllipse(cb, cx + 70, cy - 26, 150, 86);
                    g.FillEllipse(cb, cx + 150, cy + 4, 130, 66);
                }
            }

            // Distant rolling hills (sage-teal reference palette)
            Color hill1 = MathEx.LerpColor(Color.FromArgb(255, 168, 194, 184), Color.FromArgb(255, 148, 130, 140), dusk);
            Color hill2 = MathEx.LerpColor(Color.FromArgb(255, 136, 168, 158), Color.FromArgb(255, 114, 102, 118), dusk);
            using (SolidBrush h1 = new SolidBrush(hill1))
            using (SolidBrush h2 = new SolidBrush(hill2))
            {
                g.FillEllipse(h1, -200, 560, 1300, 360);
                g.FillEllipse(h1, 900, 540, 1250, 380);
                g.FillEllipse(h2, 240, 610, 1450, 320);
            }

            // Midground wooden pergola (signature visual motif from reference!)
            Color wood = MathEx.LerpColor(Color.FromArgb(255, 152, 116, 86), Color.FromArgb(255, 112, 82, 68), dusk);
            using (SolidBrush wb = new SolidBrush(wood))
            {
                g.FillRectangle(wb, 260, 410, 22, 330);
                g.FillRectangle(wb, 820, 410, 22, 330);
                g.FillRectangle(wb, 200, 392, 690, 24);
                for (int r = 0; r < 9; r++)
                {
                    g.FillRectangle(wb, 240 + r * 76, 378, 14, 20);
                }
            }

            // Stylized cloud-like flat-vector trees (left & right framing, exact reference DNA!)
            DrawStylizedTree(g, 110, 740, 1.15f, dusk, t);
            DrawStylizedTree(g, 420, 735, 0.88f, dusk, t + 1.2f);
            DrawStylizedTree(g, 1520, 740, 1.02f, dusk, t + 2.1f);
            DrawStylizedTree(g, 1810, 750, 1.22f, dusk, t + 0.7f);

            // Vintage park lamp post (turns on warmly as dusk > 0.35!)
            float lampGlow = MathEx.SmoothStep(0.35f, 0.85f, dusk);
            using (SolidBrush pole = new SolidBrush(Color.FromArgb(255, 62, 68, 72)))
            {
                g.FillRectangle(pole, 1340, 350, 14, 410);
                g.FillRectangle(pole, 1326, 342, 42, 12);
            }
            if (lampGlow > 0.01f)
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(1180, 190, 330, 330);
                    using (PathGradientBrush pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = Color.FromArgb((int)(145 * lampGlow), 255, 224, 142);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 224, 142) };
                        g.FillPath(pgb, gp);
                    }
                }
            }
            using (SolidBrush bulb = new SolidBrush(MathEx.LerpColor(Color.FromArgb(255, 220, 222, 214), Color.FromArgb(255, 255, 240, 182), lampGlow)))
            {
                g.FillEllipse(bulb, 1330, 305, 34, 42);
            }

            // Grass strip & sandy pebble path
            Color grassCol = MathEx.LerpColor(Color.FromArgb(255, 132, 166, 152), Color.FromArgb(255, 102, 114, 116), dusk);
            Color pathCol = MathEx.LerpColor(Color.FromArgb(255, 226, 215, 192), Color.FromArgb(255, 192, 166, 150), dusk);
            using (SolidBrush gb = new SolidBrush(grassCol))
            using (SolidBrush pb = new SolidBrush(pathCol))
            {
                g.FillRectangle(gb, 0, 725, _w, 355);
                g.FillRectangle(pb, 0, 790, _w, 220);
            }

            // Path pebbles
            using (SolidBrush peb = new SolidBrush(Color.FromArgb(95, 156, 142, 118)))
            {
                for (int i = 0; i < 36; i++)
                {
                    float px = (i * 197 + 45) % _w;
                    float py = 805 + ((i * 53) % 180);
                    g.FillEllipse(peb, px, py, 16 + (i % 4) * 5, 8 + (i % 3) * 3);
                }
            }

            // Wooden park bench under the shady tree (center-left)
            using (SolidBrush bWood = new SolidBrush(MathEx.LerpColor(Color.FromArgb(255, 168, 126, 88), Color.FromArgb(255, 128, 92, 72), dusk)))
            using (SolidBrush bDark = new SolidBrush(Color.FromArgb(255, 92, 68, 52)))
            {
                // Bench legs
                g.FillRectangle(bDark, 620, 780, 18, 110);
                g.FillRectangle(bDark, 1140, 780, 18, 110);
                // Backrest slats
                g.FillRectangle(bWood, 590, 690, 595, 28);
                g.FillRectangle(bWood, 590, 730, 595, 28);
                // Seat
                g.FillRectangle(bWood, 580, 775, 615, 26);
            }

            // Drifting autumn/sage leaves across the frame (elevated reference detail)
            for (int l = 0; l < 14; l++)
            {
                float lx = ((l * 185 + t * (28f + (l % 3) * 10f)) % (_w + 120)) - 60f;
                float ly = ((l * 95 + t * (16f + (l % 4) * 6f)) % 920f) + (float)Math.Sin(t * 2.2f + l) * 14f;
                Color lCol = (l % 2 == 0)
                    ? MathEx.LerpColor(Color.FromArgb(210, 198, 134, 92), Color.FromArgb(210, 214, 124, 108), dusk)
                    : MathEx.LerpColor(Color.FromArgb(190, 122, 160, 146), Color.FromArgb(190, 152, 122, 128), dusk);
                GraphicsState ls = g.Save();
                g.TranslateTransform(lx, ly);
                g.RotateTransform(t * 45f + l * 30f);
                using (SolidBrush lb = new SolidBrush(lCol))
                {
                    g.FillEllipse(lb, -9, -4, 18, 8);
                }
                g.Restore(ls);
            }

            g.Restore(st);
        }

        private void DrawStylizedTree(Graphics g, float x, float baseY, float scale, float dusk, float t)
        {
            float sway = (float)Math.Sin(t * 0.9f + x * 0.01f) * 5f * scale;
            Color trunk = MathEx.LerpColor(Color.FromArgb(255, 136, 102, 78), Color.FromArgb(255, 98, 72, 62), dusk);
            Color c1 = MathEx.LerpColor(Color.FromArgb(255, 92, 134, 124), Color.FromArgb(255, 92, 92, 106), dusk);
            Color c2 = MathEx.LerpColor(Color.FromArgb(255, 124, 164, 152), Color.FromArgb(255, 126, 112, 120), dusk);
            Color c3 = MathEx.LerpColor(Color.FromArgb(255, 156, 190, 178), Color.FromArgb(255, 158, 134, 136), dusk);

            using (SolidBrush tb = new SolidBrush(trunk))
            {
                g.FillRectangle(tb, x - 22 * scale, baseY - 360 * scale, 44 * scale, 360 * scale);
            }
            using (SolidBrush b1 = new SolidBrush(c1))
            using (SolidBrush b2 = new SolidBrush(c2))
            using (SolidBrush b3 = new SolidBrush(c3))
            {
                g.FillEllipse(b1, x - 165 * scale + sway, baseY - 560 * scale, 210 * scale, 195 * scale);
                g.FillEllipse(b1, x - 20 * scale + sway, baseY - 540 * scale, 200 * scale, 185 * scale);
                g.FillEllipse(b2, x - 110 * scale + sway * 1.1f, baseY - 640 * scale, 225 * scale, 205 * scale);
                g.FillEllipse(b3, x - 75 * scale + sway * 1.2f, baseY - 610 * scale, 145 * scale, 130 * scale);
            }
        }

        private void DrawAd3Taman(Graphics g, ShotSpec shot, float t, float dur, float p, string sc)
        {
            float dusk = 0.0f;
            float zoom = 1.0f;
            float panX = 0f;
            if (sc == "AD3_TAMAN_MASUK")
            {
                dusk = MathEx.Lerp(0.05f, 0.14f, p);
                zoom = MathEx.Lerp(1.00f, 1.05f, MathEx.EaseInOutCubic(p));
            }
            else if (sc == "AD3_TAMAN_GALIH")
            {
                dusk = MathEx.Lerp(0.14f, 0.34f, p);
                zoom = MathEx.Lerp(1.05f, 1.10f, MathEx.EaseInOutCubic(p));
            }
            else if (sc == "AD3_TAMAN_REVISI")
            {
                dusk = MathEx.Lerp(0.34f, 0.62f, p);
                zoom = MathEx.Lerp(1.10f, 1.14f, MathEx.EaseInOutCubic(p));
            }
            else // AD3_TAMAN_PERGI
            {
                dusk = MathEx.Lerp(0.62f, 0.90f, p);
                zoom = MathEx.Lerp(1.12f, 1.02f, MathEx.EaseInOutCubic(p));
            }

            DrawParkBackdrop(g, t, dusk, zoom, panX);

            GraphicsState st = g.Save();
            ApplyCamera(g, zoom, panX, 0f);

            bool senaSpeaking = IsSpeakerActive(shot, "SENA", t);
            bool tiaraSpeaking = IsSpeakerActive(shot, "TIARA", t);

            // SENA seated on left side of park bench holding iced tea
            CharPose sena = new CharPose();
            sena.X = 760f;
            sena.Y = 855f;
            sena.Scale = 1.12f;
            sena.Facing = 1f;
            sena.Seated = true;
            sena.TorsoTilt = (sc == "AD3_TAMAN_REVISI" || sc == "AD3_TAMAN_PERGI") ? 5f : (float)Math.Sin(t * 1.1f) * 1.5f;
            sena.HeadTilt = (sc == "AD3_TAMAN_REVISI" && !senaSpeaking) ? 10f : (senaSpeaking ? (float)Math.Sin(t * 3.5f) * 3f : 3f);
            sena.RightArmUpper = -22f;
            sena.LeftArmUpper = 24f;
            sena.BrowMood = (sc == "AD3_TAMAN_MASUK") ? 0 : (sc == "AD3_TAMAN_GALIH" ? 3 : 2);
            sena.Blink = MathEx.BlinkCycle(t, 1.5f, 4.1f);
            sena.MouthOpen = GetSpeakerMouth(shot, "SENA", t);
            sena.Prop = "icedtea";
            DrawCharacter(g, "SENA_PARK", sena, t);

            // Second untouched iced-tea cup sitting on bench beside Sena when Tiara is away
            if (sc == "AD3_TAMAN_PERGI" && t > dur - 3.6f)
            {
                DrawIcedTeaCup(g, 925f, 756f, t, true);
            }

            // TIARA
            CharPose tiara = new CharPose();
            tiara.Scale = 1.10f;
            tiara.Facing = -1f;
            tiara.Blink = MathEx.BlinkCycle(t, 0.7f, 3.5f);
            tiara.MouthOpen = GetSpeakerMouth(shot, "TIARA", t);

            bool drawTiara = true;
            if (sc == "AD3_TAMAN_MASUK")
            {
                // Tiara jogs smoothly in from right path (0..1.55s) then sits on bench
                float jog = MathEx.EaseInOutCubic(MathEx.Clamp(t / 1.55f, 0f, 1f));
                tiara.X = MathEx.Lerp(1780f, 995f, jog);
                tiara.Y = 855f;
                tiara.Seated = (jog > 0.94f);
                tiara.WalkAmp = (1f - jog) * 1.25f;
                tiara.WalkPhase = t * 10.5f;
                tiara.HeadTilt = tiaraSpeaking ? (float)Math.Sin(t * 5f) * 4f : -2f;
                tiara.RightArmUpper = tiaraSpeaking ? -42f + (float)Math.Sin(t * 6f) * 12f : -24f;
                tiara.BrowMood = 1;
            }
            else if (sc == "AD3_TAMAN_GALIH")
            {
                tiara.X = 995f;
                tiara.Y = 855f;
                tiara.Seated = true;
                tiara.HeadTilt = tiaraSpeaking ? (float)Math.Sin(t * 4.5f) * 4.5f : -2f;
                tiara.RightArmUpper = tiaraSpeaking ? -44f + (float)Math.Sin(t * 5.8f) * 14f : -18f;
                tiara.BrowMood = 1;
            }
            else if (sc == "AD3_TAMAN_REVISI")
            {
                tiara.X = 995f;
                tiara.Y = 855f;
                tiara.Seated = true;
                tiara.HeadTilt = tiaraSpeaking ? (float)Math.Sin(t * 3.8f) * 3.5f : -4f;
                tiara.RightArmUpper = tiaraSpeaking ? -34f + (float)Math.Sin(t * 4.2f) * 8f : -16f;
                tiara.BrowMood = 2; // gently puzzled/concerned
            }
            else // AD3_TAMAN_PERGI
            {
                float pat = MathEx.SmoothStep(0.5f, 1.3f, t) * (1f - MathEx.SmoothStep(1.8f, 2.3f, t));
                float walkAway = MathEx.EaseInOutCubic(MathEx.Clamp((t - (dur - 4.0f)) / 2.2f, 0f, 1f));
                if (walkAway >= 0.99f) drawTiara = false;
                tiara.X = MathEx.Lerp(995f, 1980f, walkAway);
                tiara.Y = 855f;
                tiara.Facing = walkAway > 0.04f ? 1f : -1f;
                tiara.Seated = (walkAway < 0.03f);
                tiara.WalkAmp = (walkAway > 0.03f) ? 1.1f : 0f;
                tiara.WalkPhase = t * 8.8f;
                tiara.RightArmUpper = pat > 0.05f ? -58f : -22f;
                tiara.BrowMood = 0;
            }

            if (drawTiara)
            {
                DrawCharacter(g, "TIARA_CASUAL", tiara, t);
            }

            g.Restore(st);
        }

        private void DrawIcedTeaCup(Graphics g, float x, float y, float t, bool melting)
        {
            // Translucent plastic cup with iced tea & condensation drops
            PointF[] cup = new PointF[] {
                new PointF(x - 15, y - 34),
                new PointF(x + 15, y - 34),
                new PointF(x + 11, y),
                new PointF(x - 11, y)
            };
            using (SolidBrush tea = new SolidBrush(Color.FromArgb(215, 174, 104, 52)))
            using (Pen rim = new Pen(Color.FromArgb(210, 240, 244, 246), 2f))
            {
                g.FillPolygon(tea, cup);
                g.DrawPolygon(rim, cup);
                // Straw
                g.DrawLine(new Pen(Color.FromArgb(230, 232, 92, 86), 3.5f), x + 2, y - 48, x - 3, y - 6);
                // Condensation drop sliding down
                float dropY = y - 28 + ((t * 12f) % 24f);
                g.FillEllipse(new SolidBrush(Color.FromArgb(165, 224, 242, 250)), x + 8, dropY, 4, 6);
            }
        }

        // ==================== ARTICULATED CHARACTER RIG ====================
        private void DrawCharacter(Graphics g, string role, CharPose p, float t)
        {
            // Color palette per character (faithful to script & reference harmony)
            Color skin = Color.FromArgb(255, 240, 206, 180);
            Color hair = Color.FromArgb(255, 36, 38, 44);
            Color top = Color.FromArgb(255, 62, 108, 104);
            Color bottom = Color.FromArgb(255, 56, 62, 70);
            Color accent = Color.FromArgb(255, 226, 218, 204);
            bool isLongHair = false;
            bool isBun = false;
            bool isBob = false;
            bool hasGlasses = false;
            bool isDress = false;

            if (role == "SENA_WEDDING")
            {
                top = Color.FromArgb(255, 58, 108, 106); // teal collared shirt
                bottom = Color.FromArgb(255, 48, 54, 62);
            }
            else if (role == "SENA_YOUNG")
            {
                top = Color.FromArgb(255, 66, 86, 108); // casual navy/slate
                bottom = Color.FromArgb(255, 58, 62, 72);
            }
            else if (role == "SENA_PARK")
            {
                top = Color.FromArgb(255, 76, 118, 110); // sage-teal casual shirt
                bottom = Color.FromArgb(255, 58, 62, 68);
            }
            else if (role == "TIARA_BRIDE")
            {
                top = Color.FromArgb(255, 248, 245, 238); // modern long-sleeve white gown
                bottom = Color.FromArgb(255, 242, 238, 228);
                isBun = true;
                isDress = true;
            }
            else if (role == "TIARA_CASUAL")
            {
                top = Color.FromArgb(255, 202, 108, 98); // warm coral-terracotta
                bottom = Color.FromArgb(255, 74, 78, 88);
                isLongHair = true;
            }
            else if (role == "MAYA")
            {
                top = Color.FromArgb(255, 186, 112, 72); // warm rust-ochre cardigan
                bottom = Color.FromArgb(255, 60, 62, 68);
                isBob = true;
            }
            else if (role == "GALIH")
            {
                top = Color.FromArgb(255, 46, 52, 64); // dark suit
                bottom = Color.FromArgb(255, 38, 42, 52);
                hasGlasses = true;
            }

            GraphicsState rootSt = g.Save();
            float breath = (float)Math.Sin(t * 2.4f + p.X * 0.01f) * 2.2f;
            float walkBob = p.WalkAmp * Math.Abs((float)Math.Sin(p.WalkPhase)) * -6f;

            g.TranslateTransform(p.X, p.Y + walkBob);
            g.ScaleTransform(p.Scale * p.Facing, p.Scale);

            // Soft ground shadow
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(46, 26, 30, 34)))
            {
                g.FillEllipse(sh, -48, -10, 96, 22);
            }

            // LEGS (grounded at Y=0)
            using (SolidBrush legB = new SolidBrush(bottom))
            using (SolidBrush shoeB = new SolidBrush(Color.FromArgb(255, 52, 46, 44)))
            {
                if (p.CrossLegged)
                {
                    g.FillEllipse(legB, -48, -32, 96, 32);
                }
                else if (p.Seated)
                {
                    // Seated thighs + shins
                    g.FillRectangle(legB, -16, -78, 52, 22);
                    g.FillRectangle(legB, 18, -74, 20, 68);
                    g.FillEllipse(shoeB, 14, -12, 34, 14);
                }
                else if (isDress)
                {
                    PointF[] skirt = new PointF[] {
                        new PointF(-32, -135),
                        new PointF(32, -135),
                        new PointF(56, -4),
                        new PointF(-56, -4)
                    };
                    g.FillPolygon(legB, skirt);
                }
                else
                {
                    float swing = (float)Math.Sin(p.WalkPhase) * 22f * p.WalkAmp;
                    DrawLimb(g, -12, -96, 18, 90, swing, bottom);
                    DrawLimb(g, 12, -96, 18, 90, -swing, bottom);
                    // Shoes
                    g.FillEllipse(shoeB, -24 + swing * 0.6f, -12, 30, 13);
                    g.FillEllipse(shoeB, 2 - swing * 0.6f, -12, 30, 13);
                }
            }

            // TORSO PIVOT (at hip)
            float hipY = p.CrossLegged ? -28f : (p.Seated ? -72f : -96f);
            g.TranslateTransform(0, hipY + breath);
            g.RotateTransform(p.TorsoTilt);

            // Back arm
            DrawArm(g, -18, -94, p.LeftArmUpper, p.LeftArmLower, top, skin);

            // Torso body
            using (GraphicsPath tp = RoundedRect(new RectangleF(-32, -108, 64, 112), 18))
            using (SolidBrush tb = new SolidBrush(top))
            {
                g.FillPath(tb, tp);
            }
            // Collar / shirt detail
            if (role == "GALIH" || role.StartsWith("SENA"))
            {
                using (SolidBrush col = new SolidBrush(Color.FromArgb(220, 244, 240, 232)))
                {
                    PointF[] v = new PointF[] { new PointF(-12, -108), new PointF(12, -108), new PointF(0, -86) };
                    g.FillPolygon(col, v);
                }
            }

            // NECK (normal short proportional neck!)
            using (SolidBrush nk = new SolidBrush(MathEx.LerpColor(skin, Color.FromArgb(255, 198, 158, 132), 0.25f)))
            {
                g.FillRectangle(nk, -9, -120, 18, 16);
            }

            // HEAD PIVOT
            GraphicsState headSt = g.Save();
            g.TranslateTransform(0, -120);
            g.RotateTransform(p.HeadTilt);

            // Back hair layer
            using (SolidBrush hb = new SolidBrush(hair))
            {
                if (isLongHair)
                {
                    g.FillPath(hb, RoundedRect(new RectangleF(-44, -68, 88, 128), 28));
                }
                else if (isBob)
                {
                    g.FillPath(hb, RoundedRect(new RectangleF(-42, -68, 84, 86), 28));
                }
                else if (isBun)
                {
                    g.FillEllipse(hb, -46, -78, 36, 36); // neat back bun (sanggul rapi)
                }
            }

            // Head shape
            using (SolidBrush sk = new SolidBrush(skin))
            {
                g.FillEllipse(sk, -38, -74, 76, 76);
            }

            // Front hair / bangs
            using (SolidBrush hb = new SolidBrush(hair))
            {
                g.FillPie(hb, -40, -78, 80, 56, 180, 180);
                if (!isLongHair && !isBob && !isBun)
                {
                    // Short neat side-part hair for Sena/Galih
                    g.FillEllipse(hb, -40, -74, 24, 34);
                }
                else
                {
                    // Soft side bangs
                    g.FillEllipse(hb, -38, -62, 18, 36);
                }
            }

            // Soft blush
            using (SolidBrush bl = new SolidBrush(Color.FromArgb(55, 224, 130, 124)))
            {
                g.FillEllipse(bl, -24, -26, 14, 8);
                g.FillEllipse(bl, 12, -26, 14, 8);
            }

            // EYES (with smooth blinking!)
            float eyeH = Math.Max(1.8f, 9.5f * (1.0f - p.Blink));
            using (SolidBrush eb = new SolidBrush(Color.FromArgb(255, 34, 36, 42)))
            {
                g.FillEllipse(eb, -16, -42 + (9.5f - eyeH) * 0.5f, 8.5f, eyeH);
                g.FillEllipse(eb, 11, -42 + (9.5f - eyeH) * 0.5f, 8.5f, eyeH);
                if (p.Blink < 0.4f)
                {
                    using (SolidBrush hl = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(hl, -13, -40, 3, 3);
                        g.FillEllipse(hl, 14, -40, 3, 3);
                    }
                }
            }

            // Round glasses for Galih
            if (hasGlasses)
            {
                using (Pen gl = new Pen(Color.FromArgb(255, 42, 46, 54), 2.8f))
                {
                    g.DrawEllipse(gl, -23, -49, 22, 22);
                    g.DrawEllipse(gl, 4, -49, 22, 22);
                    g.DrawLine(gl, -1, -38, 4, -38);
                }
            }

            // Expressive Eyebrows
            using (Pen brow = new Pen(hair, 2.6f))
            {
                brow.StartCap = LineCap.Round;
                brow.EndCap = LineCap.Round;
                float dyL = (p.BrowMood == 2) ? 3f : (p.BrowMood == 1 ? -2f : 0f);
                float dyR = (p.BrowMood == 2) ? -2f : (p.BrowMood == 1 ? -2f : 0f);
                g.DrawLine(brow, -20, -52 + dyL, -6, -52 + dyR);
                g.DrawLine(brow, 8, -52 + dyR, 22, -52 + dyL);
            }

            // MOUTH (STRICTLY ACTIVE SPEAKER ONLY!)
            if (p.MouthOpen >= 0.04f)
            {
                float mw = 10f + p.MouthOpen * 9f;
                float mh = 4f + p.MouthOpen * 12f;
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(255, 134, 58, 62)))
                {
                    g.FillEllipse(mb, 2f - mw * 0.5f, -19f - mh * 0.35f, mw, mh);
                }
            }
            else
            {
                using (Pen mp = new Pen(Color.FromArgb(255, 118, 72, 68), 2.4f))
                {
                    mp.StartCap = LineCap.Round;
                    mp.EndCap = LineCap.Round;
                    if (p.BrowMood == 1)
                    {
                        g.DrawArc(mp, -7, -25, 18, 12, 15, 150); // warm smile
                    }
                    else
                    {
                        g.DrawLine(mp, -5, -17, 9, -17); // calm/wistful closed mouth
                    }
                }
            }

            g.Restore(headSt);

            // Front arm + Props
            DrawArm(g, 16, -94, p.RightArmUpper, p.RightArmLower, top, skin);

            // Props attached smoothly
            if (p.Prop == "camera_eye" || p.Prop == "camera_low")
            {
                float cy = (p.Prop == "camera_eye") ? MathEx.Lerp(-70f, -142f, p.PropT) : -68f;
                float cx = (p.Prop == "camera_eye") ? MathEx.Lerp(18f, 34f, p.PropT) : 14f;
                using (Pen strap = new Pen(Color.FromArgb(255, 36, 38, 42), 3f))
                {
                    g.DrawLine(strap, -10, -106, cx, cy + 8);
                    g.DrawLine(strap, 10, -106, cx + 16, cy + 8);
                }
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(255, 42, 46, 54)))
                {
                    g.FillRectangle(cb, cx - 14, cy, 38, 24);
                    g.FillRectangle(cb, cx + 22, cy + 5, 12, 14);
                }
            }
            else if (p.Prop == "battery")
            {
                using (SolidBrush bat = new SolidBrush(Color.FromArgb(255, 58, 64, 72)))
                using (SolidBrush grn = new SolidBrush(Color.FromArgb(255, 92, 198, 122)))
                {
                    g.FillRectangle(bat, 28, -74, 16, 22);
                    g.FillRectangle(grn, 31, -71, 10, 5);
                }
            }
            else if (p.Prop == "bouquet")
            {
                using (SolidBrush lf = new SolidBrush(Color.FromArgb(255, 104, 142, 126)))
                using (SolidBrush fl = new SolidBrush(Color.FromArgb(255, 250, 232, 224)))
                using (SolidBrush rs = new SolidBrush(Color.FromArgb(255, 226, 152, 148)))
                {
                    g.FillEllipse(lf, 18, -72, 40, 32);
                    g.FillEllipse(fl, 22, -76, 18, 18);
                    g.FillEllipse(rs, 36, -72, 16, 16);
                    g.FillEllipse(fl, 28, -62, 16, 16);
                }
            }
            else if (p.Prop == "ukulele")
            {
                GraphicsState us = g.Save();
                g.TranslateTransform(18, -44);
                g.RotateTransform(-18f);
                using (SolidBrush uWood = new SolidBrush(Color.FromArgb(255, 188, 132, 78)))
                using (SolidBrush uHole = new SolidBrush(Color.FromArgb(255, 68, 44, 28)))
                {
                    g.FillEllipse(uWood, -28, -18, 46, 36);
                    g.FillRectangle(uWood, 12, -5, 48, 10);
                    g.FillEllipse(uHole, -8, -7, 14, 14);
                }
                g.Restore(us);
            }
            else if (p.Prop == "pencil")
            {
                using (Pen pen = new Pen(Color.FromArgb(255, 224, 178, 72), 4f))
                {
                    g.DrawLine(pen, 26, -60, 56, -48);
                }
            }
            else if (p.Prop == "phone")
            {
                using (SolidBrush ph = new SolidBrush(Color.FromArgb(255, 42, 48, 56)))
                {
                    g.FillRectangle(ph, 22, -142, 14, 26);
                }
            }
            else if (p.Prop == "icedtea")
            {
                DrawIcedTeaCup(g, 38, -50, t, false);
            }

            g.Restore(rootSt);
        }

        private void DrawLimb(Graphics g, float x, float y, float w, float len, float angleDeg, Color col)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angleDeg);
            using (SolidBrush sb = new SolidBrush(col))
            {
                g.FillPath(sb, RoundedRect(new RectangleF(-w * 0.5f, 0, w, len), w * 0.45f));
            }
            g.Restore(st);
        }

        private void DrawArm(Graphics g, float x, float y, float upperDeg, float lowerDeg, Color sleeveCol, Color skinCol)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(upperDeg);
            using (SolidBrush sb = new SolidBrush(sleeveCol))
            {
                g.FillPath(sb, RoundedRect(new RectangleF(-8, 0, 16, 46), 7));
            }
            g.TranslateTransform(0, 42);
            g.RotateTransform(lowerDeg);
            using (SolidBrush sk = new SolidBrush(skinCol))
            {
                g.FillPath(sk, RoundedRect(new RectangleF(-6.5f, 0, 13, 40), 6));
                g.FillEllipse(sk, -8, 34, 16, 16);
            }
            g.Restore(st);
        }

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
