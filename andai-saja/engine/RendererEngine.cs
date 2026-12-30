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
                    if (shot.Scene != null && shot.Scene.StartsWith("AD2_KOS", StringComparison.Ordinal))
                    {
                        DrawCinematicVignette(g, 34);
                    }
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

        // Subtle edge falloff gives the night-room shots a more photographic, cinematic depth
        // without changing the established warm gouache palette or crushing the shadows.
        private void DrawCinematicVignette(Graphics g, int strength)
        {
            using (GraphicsPath oval = new GraphicsPath())
            {
                oval.AddEllipse(-120f, -90f, _w + 240f, _h + 180f);
                using (PathGradientBrush vignette = new PathGradientBrush(oval))
                {
                    vignette.CenterColor = Color.FromArgb(0, 16, 18, 22);
                    vignette.SurroundColors = new Color[] {
                        Color.FromArgb(strength, 20, 23, 28)
                    };
                    g.FillPath(vignette, oval);
                }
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

            // Soft contact shadow: concentrated beneath the character, feathered at the edges.
            using (GraphicsPath shadowPath = new GraphicsPath())
            {
                shadowPath.AddEllipse(-53f, -12f, 106f, 25f);
                using (PathGradientBrush shadow = new PathGradientBrush(shadowPath))
                {
                    shadow.CenterColor = Color.FromArgb(66, 28, 30, 34);
                    shadow.SurroundColors = new Color[] { Color.FromArgb(0, 28, 30, 34) };
                    g.FillPath(shadow, shadowPath);
                }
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
                    // Shoes: shaped toe, dark welt and a small leather highlight.
                    float shoeX1 = -24f + swing * 0.6f;
                    float shoeX2 = 2f - swing * 0.6f;
                    g.FillEllipse(shoeB, shoeX1, -13f, 31f, 15f);
                    g.FillEllipse(shoeB, shoeX2, -13f, 31f, 15f);
                    using (Pen sole = new Pen(Color.FromArgb(180, 30, 29, 30), 1.5f))
                    using (Pen shoeLight = new Pen(Color.FromArgb(92, 255, 238, 213), 1.0f))
                    {
                        g.DrawArc(sole, shoeX1, -12f, 31f, 15f, 8f, 165f);
                        g.DrawArc(sole, shoeX2, -12f, 31f, 15f, 8f, 165f);
                        g.DrawLine(shoeLight, shoeX1 + 5f, -9f, shoeX1 + 16f, -10f);
                        g.DrawLine(shoeLight, shoeX2 + 5f, -9f, shoeX2 + 16f, -10f);
                    }
                }
            }

            // TORSO PIVOT (at hip)
            float hipY = p.CrossLegged ? -28f : (p.Seated ? -72f : -96f);
            g.TranslateTransform(0, hipY + breath);
            g.RotateTransform(p.TorsoTilt);

            // Back arm
            DrawArm(g, -18, -94, p.LeftArmUpper, p.LeftArmLower, top, skin);

            // Torso body: softly shaded fabric with restrained gouache-like folds.
            using (GraphicsPath tp = RoundedRect(new RectangleF(-32, -108, 64, 112), 18))
            using (LinearGradientBrush tb = new LinearGradientBrush(
                new RectangleF(-32, -108, 64, 112),
                MathEx.LerpColor(top, Color.White, 0.16f),
                MathEx.LerpColor(top, Color.Black, 0.20f),
                LinearGradientMode.Horizontal))
            {
                g.FillPath(tb, tp);
                using (Pen seam = new Pen(Color.FromArgb(72, 24, 28, 31), 1.1f))
                using (Pen lightFold = new Pen(Color.FromArgb(74, 255, 247, 230), 1.5f))
                {
                    seam.StartCap = LineCap.Round;
                    seam.EndCap = LineCap.Round;
                    lightFold.StartCap = LineCap.Round;
                    lightFold.EndCap = LineCap.Round;
                    g.DrawLine(seam, 0f, -101f, 0f, -18f);
                    g.DrawBezier(lightFold, -25f, -83f, -18f, -71f, -18f, -52f, -23f, -38f);
                    g.DrawBezier(seam, 24f, -78f, 17f, -62f, 20f, -48f, 26f, -34f);
                    g.DrawLine(lightFold, -18f, -15f, 15f, -15f);
                }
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

            // Head shape: a softer jaw and cheek silhouette instead of a perfect circle.
            using (GraphicsPath face = new GraphicsPath())
            {
                face.StartFigure();
                face.AddBezier(-36f, -61f, -36f, -77f, -17f, -79f, 0f, -77f);
                face.AddBezier(0f, -77f, 28f, -77f, 39f, -58f, 38f, -39f);
                face.AddBezier(38f, -39f, 40f, -20f, 26f, -5f, 10f, 1f);
                face.AddBezier(10f, 1f, -3f, 6f, -18f, 1f, -28f, -12f);
                face.AddBezier(-28f, -12f, -39f, -26f, -41f, -46f, -36f, -61f);
                face.CloseFigure();

                RectangleF faceBounds = new RectangleF(-41f, -79f, 82f, 86f);
                using (LinearGradientBrush skinBrush = new LinearGradientBrush(
                    faceBounds,
                    MathEx.LerpColor(skin, Color.FromArgb(255, 193, 145, 122), 0.24f),
                    MathEx.LerpColor(skin, Color.FromArgb(255, 255, 231, 207), 0.16f),
                    LinearGradientMode.Horizontal))
                using (Pen faceEdge = new Pen(Color.FromArgb(48, 113, 77, 65), 1.0f))
                {
                    g.FillPath(skinBrush, face);
                    g.DrawPath(faceEdge, face);
                }

                // Broad cheek light and a very soft temple shadow add facial volume.
                using (SolidBrush cheekLight = new SolidBrush(Color.FromArgb(30, 255, 242, 222)))
                using (SolidBrush templeShade = new SolidBrush(Color.FromArgb(22, 105, 73, 65)))
                {
                    g.FillEllipse(cheekLight, -28f, -34f, 21f, 13f);
                    g.FillEllipse(cheekLight, 8f, -34f, 21f, 13f);
                    g.FillEllipse(templeShade, 25f, -53f, 10f, 39f);
                }
            }

            // Front hair: layered side-part silhouette with hand-painted strand highlights.
            using (LinearGradientBrush hairBrush = new LinearGradientBrush(
                new RectangleF(-43f, -80f, 86f, 54f),
                Color.FromArgb(255, 63, 62, 63),
                Color.FromArgb(255, 20, 24, 30),
                LinearGradientMode.Vertical))
            using (GraphicsPath fringe = new GraphicsPath())
            using (Pen hairLight = new Pen(Color.FromArgb(88, 177, 157, 139), 1.7f))
            using (Pen hairMid = new Pen(Color.FromArgb(58, 224, 203, 178), 1.0f))
            {
                fringe.StartFigure();
                fringe.AddBezier(-40f, -42f, -43f, -72f, -20f, -82f, 4f, -79f);
                fringe.AddBezier(4f, -79f, 23f, -79f, 39f, -69f, 40f, -48f);
                fringe.AddBezier(40f, -48f, 27f, -57f, 14f, -61f, 1f, -59f);
                fringe.AddBezier(1f, -59f, -12f, -57f, -23f, -47f, -32f, -38f);
                fringe.CloseFigure();
                g.FillPath(hairBrush, fringe);

                g.DrawBezier(hairLight, -29f, -69f, -16f, -78f, 4f, -77f, 22f, -66f);
                g.DrawBezier(hairMid, -34f, -57f, -23f, -68f, -10f, -70f, 3f, -67f);
                g.DrawBezier(hairLight, -8f, -74f, 7f, -76f, 21f, -69f, 31f, -59f);
                if (!isLongHair && !isBob && !isBun)
                {
                    using (SolidBrush sideLock = new SolidBrush(Color.FromArgb(255, 30, 32, 38)))
                        g.FillPath(sideLock, RoundedRect(new RectangleF(-41f, -63f, 15f, 29f), 7f));
                }
                else
                {
                    using (SolidBrush sideLock = new SolidBrush(Color.FromArgb(255, 30, 32, 38)))
                        g.FillPath(sideLock, RoundedRect(new RectangleF(-40f, -59f, 17f, 34f), 8f));
                }
            }

            // Soft blush
            using (SolidBrush bl = new SolidBrush(Color.FromArgb(55, 224, 130, 124)))
            {
                g.FillEllipse(bl, -24, -26, 14, 8);
                g.FillEllipse(bl, 12, -26, 14, 8);
            }

            // EYES: sclera, iris, pupil, catchlight and upper eyelid; blink remains driven by the existing rig.
            float eyeH = Math.Max(1.8f, 10.5f * (1.0f - p.Blink));
            float eyeY = -43f + (10.5f - eyeH) * 0.5f;
            using (SolidBrush sclera = new SolidBrush(Color.FromArgb(238, 255, 246, 231)))
            using (SolidBrush iris = new SolidBrush(Color.FromArgb(255, 93, 66, 49)))
            using (SolidBrush pupil = new SolidBrush(Color.FromArgb(255, 26, 27, 31)))
            using (SolidBrush catchlight = new SolidBrush(Color.FromArgb(245, 255, 255, 246)))
            using (Pen lid = new Pen(Color.FromArgb(190, 73, 53, 48), 1.5f))
            {
                g.FillEllipse(sclera, -17f, eyeY, 11f, eyeH);
                g.FillEllipse(sclera, 10f, eyeY, 11f, eyeH);
                if (p.Blink < 0.72f)
                {
                    float irisY = eyeY + Math.Max(0f, (eyeH - 7f) * 0.5f);
                    g.FillEllipse(iris, -14.5f, irisY, 6.5f, Math.Min(7f, eyeH));
                    g.FillEllipse(iris, 12.5f, irisY, 6.5f, Math.Min(7f, eyeH));
                    g.FillEllipse(pupil, -13.4f, irisY + 1f, 4.3f, Math.Max(2f, Math.Min(5f, eyeH - 1f)));
                    g.FillEllipse(pupil, 13.6f, irisY + 1f, 4.3f, Math.Max(2f, Math.Min(5f, eyeH - 1f)));
                    g.FillEllipse(catchlight, -12.8f, irisY + 1f, 2.1f, 2.1f);
                    g.FillEllipse(catchlight, 14.2f, irisY + 1f, 2.1f, 2.1f);
                }
                g.DrawArc(lid, -18f, eyeY - 1.4f, 13f, Math.Max(3f, eyeH + 3f), 188f, 164f);
                g.DrawArc(lid, 9f, eyeY - 1.4f, 13f, Math.Max(3f, eyeH + 3f), 188f, 164f);
            }

            // Nose bridge and nostril are deliberately understated to retain the illustrated style.
            using (Pen noseShade = new Pen(Color.FromArgb(88, 126, 83, 70), 1.25f))
            using (Pen noseLight = new Pen(Color.FromArgb(92, 255, 239, 218), 1.0f))
            {
                noseShade.StartCap = LineCap.Round;
                noseShade.EndCap = LineCap.Round;
                noseLight.StartCap = LineCap.Round;
                noseLight.EndCap = LineCap.Round;
                g.DrawBezier(noseShade, 1f, -34f, 0f, -29f, -1f, -25f, 1f, -23f);
                g.DrawLine(noseLight, -1f, -23f, 3f, -23f);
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

            // Expressive curved eyebrows with mood-driven asymmetry.
            using (Pen brow = new Pen(Color.FromArgb(235, 48, 39, 37), 2.4f))
            using (Pen browSoft = new Pen(Color.FromArgb(90, 202, 169, 144), 1.0f))
            {
                brow.StartCap = LineCap.Round;
                brow.EndCap = LineCap.Round;
                float dyL = (p.BrowMood == 2) ? 3.2f : (p.BrowMood == 1 ? -2.2f : 0f);
                float dyR = (p.BrowMood == 2) ? -1.8f : (p.BrowMood == 1 ? -2.0f : 0f);
                g.DrawBezier(brow, -21f, -51f + dyL, -16f, -55f + dyL, -10f, -55f + dyR, -5f, -51f + dyR);
                g.DrawBezier(brow, 8f, -51f + dyR, 13f, -55f + dyR, 19f, -55f + dyL, 23f, -51f + dyL);
                g.DrawLine(browSoft, -18f, -52f + dyL, -8f, -52f + dyR);
                g.DrawLine(browSoft, 11f, -52f + dyR, 21f, -52f + dyL);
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

            // Hand landmarks are derived from the same two-segment arm rig, so held props follow the wrist.
            PointF rightHand = GetArmHandPoint(16f, -94f, p.RightArmUpper, p.RightArmLower);
            PointF leftHand = GetArmHandPoint(-18f, -94f, p.LeftArmUpper, p.LeftArmLower);

            // Front arm + Props
            DrawArm(g, 16, -94, p.RightArmUpper, p.RightArmLower, top, skin);

            // Props attached smoothly
            if (p.Prop == "camera_eye" || p.Prop == "camera_low")
            {
                float cx = (p.Prop == "camera_eye")
                    ? MathEx.Lerp(rightHand.X - 12f, 30f, p.PropT)
                    : rightHand.X - 12f;
                float cy = (p.Prop == "camera_eye")
                    ? MathEx.Lerp(rightHand.Y - 12f, -142f, p.PropT)
                    : rightHand.Y - 12f;
                using (Pen strap = new Pen(Color.FromArgb(255, 36, 38, 42), 3f))
                {
                    g.DrawLine(strap, -10f, -106f, cx, cy + 8f);
                    g.DrawLine(strap, 10f, -106f, cx + 16f, cy + 8f);
                }
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(255, 42, 46, 54)))
                {
                    g.FillRectangle(cb, cx - 14, cy, 38, 24);
                    g.FillRectangle(cb, cx + 22, cy + 5, 12, 14);
                }
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "battery")
            {
                using (SolidBrush bat = new SolidBrush(Color.FromArgb(255, 58, 64, 72)))
                using (SolidBrush grn = new SolidBrush(Color.FromArgb(255, 92, 198, 122)))
                {
                    g.FillRectangle(bat, rightHand.X - 7f, rightHand.Y - 13f, 16f, 22f);
                    g.FillRectangle(grn, rightHand.X - 4f, rightHand.Y - 10f, 10f, 5f);
                }
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "bouquet")
            {
                using (SolidBrush lf = new SolidBrush(Color.FromArgb(255, 104, 142, 126)))
                using (SolidBrush fl = new SolidBrush(Color.FromArgb(255, 250, 232, 224)))
                using (SolidBrush rs = new SolidBrush(Color.FromArgb(255, 226, 152, 148)))
                {
                    g.FillEllipse(lf, rightHand.X - 18f, rightHand.Y - 25f, 40f, 32f);
                    g.FillEllipse(fl, rightHand.X - 14f, rightHand.Y - 29f, 18f, 18f);
                    g.FillEllipse(rs, rightHand.X, rightHand.Y - 25f, 16f, 16f);
                    g.FillEllipse(fl, rightHand.X - 8f, rightHand.Y - 15f, 16f, 16f);
                }
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "ukulele")
            {
                // The instrument is positioned from both wrist landmarks; the neck reaches the fretting hand.
                // The soundbox stays near the strumming (right) hand; the neck is aimed at the fretting wrist.
                PointF ukeCenter = new PointF(rightHand.X - 18f, rightHand.Y - 13f);
                float neckDx = leftHand.X - ukeCenter.X;
                float neckDy = leftHand.Y - ukeCenter.Y;
                float neckLength = (float)Math.Sqrt(neckDx * neckDx + neckDy * neckDy);
                float neckAngle = (float)(Math.Atan2(neckDy, neckDx) * 180.0 / Math.PI);
                float ukeRotation = neckAngle - 180f;
                GraphicsState us = g.Save();
                g.TranslateTransform(ukeCenter.X, ukeCenter.Y);
                g.RotateTransform(ukeRotation);
                using (SolidBrush wood = new SolidBrush(Color.FromArgb(255, 178, 119, 69)))
                using (LinearGradientBrush bodyWood = new LinearGradientBrush(
                    new RectangleF(-21f, -17f, 40f, 34f),
                    Color.FromArgb(255, 224, 174, 119),
                    Color.FromArgb(255, 116, 68, 42),
                    LinearGradientMode.Horizontal))
                using (SolidBrush soundHole = new SolidBrush(Color.FromArgb(255, 65, 42, 29)))
                using (Pen bodyEdge = new Pen(Color.FromArgb(125, 78, 47, 31), 1.2f))
                using (Pen neck = new Pen(wood, 9f))
                using (Pen fret = new Pen(Color.FromArgb(205, 236, 207, 157), 1.1f))
                using (Pen stringPen = new Pen(Color.FromArgb(205, 245, 225, 190), 0.7f))
                {
                    g.FillEllipse(bodyWood, -21f, -17f, 40f, 34f);
                    g.DrawEllipse(bodyEdge, -21f, -17f, 40f, 34f);
                    g.FillEllipse(soundHole, -9f, -5f, 10f, 10f);
                    float neckEnd = Math.Max(58f, neckLength);
                    g.DrawLine(neck, -12f, -1f, -neckEnd, 0f);
                    for (int fretIndex = 1; fretIndex <= 5; fretIndex++)
                    {
                        float fx = -12f - (neckEnd - 12f) * fretIndex / 6f;
                        g.DrawLine(fret, fx, -5f, fx, 5f);
                    }
                    g.DrawLine(stringPen, -3f, -4f, -neckEnd, -4f);
                    g.DrawLine(stringPen, -3f, -1f, -neckEnd, -1f);
                    g.DrawLine(stringPen, -3f, 2f, -neckEnd, 2f);
                }
                g.Restore(us);
                // The fretting hand lands at the neck end; the strumming hand overlaps the soundbox.
                DrawHandOverlay(g, leftHand, skin);
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "pencil")
            {
                using (Pen pencilBody = new Pen(Color.FromArgb(255, 205, 151, 55), 4.2f))
                using (Pen pencilHighlight = new Pen(Color.FromArgb(170, 255, 224, 145), 1.0f))
                {
                    g.DrawLine(pencilBody, rightHand.X - 3f, rightHand.Y - 2f, rightHand.X + 28f, rightHand.Y - 13f);
                    g.DrawLine(pencilHighlight, rightHand.X - 2f, rightHand.Y - 3.5f, rightHand.X + 26f, rightHand.Y - 14.5f);
                }
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "phone")
            {
                using (GraphicsPath phonePath = RoundedRect(
                    new RectangleF(rightHand.X - 8f, rightHand.Y - 34f, 18f, 31f), 4f))
                using (LinearGradientBrush ph = new LinearGradientBrush(
                    new RectangleF(rightHand.X - 8f, rightHand.Y - 34f, 18f, 31f),
                    Color.FromArgb(255, 74, 82, 91),
                    Color.FromArgb(255, 25, 29, 35),
                    LinearGradientMode.Horizontal))
                using (Pen phoneEdge = new Pen(Color.FromArgb(220, 17, 20, 24), 1.2f))
                {
                    g.FillPath(ph, phonePath);
                    g.DrawPath(phoneEdge, phonePath);
                    using (SolidBrush screen = new SolidBrush(Color.FromArgb(210, 202, 225, 233)))
                        g.FillRectangle(screen, rightHand.X - 5.5f, rightHand.Y - 29f, 13f, 20f);
                }
                DrawHandOverlay(g, rightHand, skin);
            }
            else if (p.Prop == "icedtea")
            {
                DrawIcedTeaCup(g, rightHand.X + 2f, rightHand.Y - 18f, t, false);
                DrawHandOverlay(g, rightHand, skin);
            }

            g.Restore(rootSt);
        }

        // Returns the wrist position generated by the same articulated arm angles used for drawing.
        private PointF GetArmHandPoint(float x, float y, float upperDeg, float lowerDeg)
        {
            double a1 = upperDeg * Math.PI / 180.0;
            double a2 = (upperDeg + lowerDeg) * Math.PI / 180.0;
            float wristX = x - (float)Math.Sin(a1) * 42f - (float)Math.Sin(a2) * 42f;
            float wristY = y + (float)Math.Cos(a1) * 42f + (float)Math.Cos(a2) * 42f;
            return new PointF(wristX, wristY);
        }

        private void DrawHandOverlay(Graphics g, PointF hand, Color skinCol)
        {
            RectangleF palm = new RectangleF(hand.X - 7f, hand.Y - 7f, 14f, 12f);
            using (LinearGradientBrush palmBrush = new LinearGradientBrush(
                palm,
                MathEx.LerpColor(skinCol, Color.White, 0.18f),
                MathEx.LerpColor(skinCol, Color.FromArgb(255, 154, 107, 88), 0.20f),
                LinearGradientMode.Horizontal))
            using (Pen crease = new Pen(Color.FromArgb(75, 111, 72, 61), 0.8f))
            {
                g.FillEllipse(palmBrush, palm);
                g.DrawArc(crease, hand.X - 4.5f, hand.Y - 2f, 8f, 5f, 8f, 145f);
                g.DrawLine(crease, hand.X + 1.5f, hand.Y + 1f, hand.X + 3.5f, hand.Y + 3f);
            }
        }

        private void DrawLimb(Graphics g, float x, float y, float w, float len, float angleDeg, Color col)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(angleDeg);
            RectangleF limbRect = new RectangleF(-w * 0.5f, 0f, w, len);
            using (GraphicsPath limb = RoundedRect(limbRect, w * 0.45f))
            using (LinearGradientBrush sb = new LinearGradientBrush(
                limbRect,
                MathEx.LerpColor(col, Color.White, 0.12f),
                MathEx.LerpColor(col, Color.Black, 0.18f),
                LinearGradientMode.Horizontal))
            using (Pen edge = new Pen(Color.FromArgb(38, 45, 40, 39), 0.9f))
            {
                g.FillPath(sb, limb);
                g.DrawPath(edge, limb);
                using (Pen highlight = new Pen(Color.FromArgb(62, 255, 247, 232), 1.0f))
                    g.DrawLine(highlight, -w * 0.20f, 8f, -w * 0.20f, len - 9f);
            }
            g.Restore(st);
        }

        private void DrawArm(Graphics g, float x, float y, float upperDeg, float lowerDeg, Color sleeveCol, Color skinCol)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(upperDeg);

            RectangleF sleeveRect = new RectangleF(-8f, 0f, 16f, 46f);
            using (GraphicsPath sleeve = RoundedRect(sleeveRect, 7f))
            using (LinearGradientBrush sleeveBrush = new LinearGradientBrush(
                sleeveRect,
                MathEx.LerpColor(sleeveCol, Color.White, 0.15f),
                MathEx.LerpColor(sleeveCol, Color.Black, 0.19f),
                LinearGradientMode.Horizontal))
            using (Pen sleeveSeam = new Pen(Color.FromArgb(74, 31, 34, 35), 0.9f))
            {
                g.FillPath(sleeveBrush, sleeve);
                g.DrawPath(sleeveSeam, sleeve);
                using (Pen fold = new Pen(Color.FromArgb(72, 255, 247, 230), 1.1f))
                {
                    fold.StartCap = LineCap.Round;
                    fold.EndCap = LineCap.Round;
                    g.DrawBezier(fold, -5f, 11f, -2f, 18f, -4f, 27f, -5f, 35f);
                }
            }

            // Elbow volume at the joint, followed by a shaded forearm.
            using (SolidBrush jointShadow = new SolidBrush(Color.FromArgb(38, 65, 42, 36)))
                g.FillEllipse(jointShadow, -7.5f, 36f, 15f, 15f);

            g.TranslateTransform(0f, 42f);
            g.RotateTransform(lowerDeg);
            RectangleF forearmRect = new RectangleF(-6.5f, 0f, 13f, 42f);
            using (GraphicsPath forearm = RoundedRect(forearmRect, 6f))
            using (LinearGradientBrush skinBrush = new LinearGradientBrush(
                forearmRect,
                MathEx.LerpColor(skinCol, Color.White, 0.16f),
                MathEx.LerpColor(skinCol, Color.FromArgb(255, 145, 99, 82), 0.18f),
                LinearGradientMode.Horizontal))
            using (Pen skinEdge = new Pen(Color.FromArgb(36, 92, 61, 52), 0.8f))
            {
                g.FillPath(skinBrush, forearm);
                g.DrawPath(skinEdge, forearm);
                using (Pen highlight = new Pen(Color.FromArgb(85, 255, 237, 212), 1.0f))
                    g.DrawLine(highlight, -2.8f, 7f, -2.8f, 33f);
            }

            // Palm and fingers: small, controlled shapes so hands read as hands at 1080p.
            using (LinearGradientBrush handBrush = new LinearGradientBrush(
                new RectangleF(-8f, 33f, 16f, 18f),
                MathEx.LerpColor(skinCol, Color.White, 0.14f),
                MathEx.LerpColor(skinCol, Color.FromArgb(255, 145, 99, 82), 0.15f),
                LinearGradientMode.Horizontal))
            using (Pen fingerLine = new Pen(Color.FromArgb(78, 112, 73, 62), 0.75f))
            {
                g.FillEllipse(handBrush, -8f, 33f, 16f, 18f);
                for (int i = 0; i < 4; i++)
                {
                    float fx = -5.6f + i * 3.5f;
                    g.FillPath(handBrush, RoundedRect(new RectangleF(fx, 43f, 3.2f, 8f - Math.Abs(1.5f - i) * 0.5f), 1.5f));
                    g.DrawLine(fingerLine, fx + 0.7f, 47f, fx + 2.4f, 47f);
                }
                g.DrawArc(fingerLine, -5f, 39f, 9f, 8f, 195f, 125f);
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
