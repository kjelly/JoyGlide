using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace JoyGlide
{
    /// <summary>
    /// Draws JoyGlide's icon: a gamepad, plus a mouse cursor on the application
    /// icon (the pad drives the pointer). The same gamepad shape is used for the
    /// executable/window icon and for the tray icon, so they read as one product.
    /// All geometry is in a 0..1 unit square and scaled to the requested size.
    /// </summary>
    internal static class AppIcon
    {
        /// <summary>Sizes written to JoyGlide.ico.</summary>
        internal static readonly int[] IcoSizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

        internal static readonly Color ActiveColor = Color.FromArgb(0, 150, 235);
        internal static readonly Color InactiveColor = Color.FromArgb(128, 128, 128);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        // ── Shapes ──────────────────────────────────────────────────────────

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>Gamepad silhouette: a rounded body with two grips, centred in the unit square.</summary>
        private static GraphicsPath GamepadPath()
        {
            var path = new GraphicsPath(FillMode.Winding);
            using (var body = RoundedRect(new RectangleF(0.03f, 0.17f, 0.94f, 0.48f), 0.20f))
                path.AddPath(body, false);
            path.AddEllipse(0.03f, 0.40f, 0.38f, 0.44f);   // left grip
            path.AddEllipse(0.59f, 0.40f, 0.38f, 0.44f);   // right grip
            return path;
        }

        /// <summary>Classic arrow pointer, tip at (0,0), 1 unit tall.</summary>
        private static GraphicsPath CursorPath()
        {
            var path = new GraphicsPath();
            path.AddPolygon(new[]
            {
                new PointF(0f, 0f), new PointF(0f, 0.84f), new PointF(0.21f, 0.63f),
                new PointF(0.37f, 1.00f), new PointF(0.50f, 0.95f), new PointF(0.34f, 0.60f),
                new PointF(0.63f, 0.60f),
            });
            return path;
        }

        private static void Prepare(Graphics g, int size)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            g.ScaleTransform(size, size);
        }

        // ── Application icon ────────────────────────────────────────────────

        /// <summary>White gamepad on a blue rounded tile, with a cursor from 32 px up.</summary>
        internal static Bitmap RenderApp(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            Prepare(g, size);

            var top = Color.FromArgb(40, 175, 255);
            var bottom = Color.FromArgb(0, 105, 205);
            using (var tile = RoundedRect(new RectangleF(0.02f, 0.02f, 0.96f, 0.96f), 0.22f))
            using (var fill = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 1), top, bottom))
                g.FillPath(fill, tile);

            // The pad sits slightly high and inset so the cursor has room below it.
            bool withCursor = size >= 32;
            var state = g.Save();
            float scale = size >= 24 ? 0.74f : 0.84f;   // tiny sizes need every pixel
            g.TranslateTransform((1 - scale) / 2, withCursor ? 0.06f : (1 - scale) / 2);
            g.ScaleTransform(scale, scale);
            using (var pad = GamepadPath())
                g.FillPath(Brushes.White, pad);

            // Controls are cut out in the tile colour; skipped where they would be sub-pixel.
            if (size >= 24)
            {
                using var cut = new SolidBrush(Color.FromArgb(0, 125, 220));
                g.FillRectangle(cut, 0.17f, 0.365f, 0.22f, 0.07f);   // d-pad, horizontal
                g.FillRectangle(cut, 0.245f, 0.29f, 0.07f, 0.22f);   // d-pad, vertical
                g.FillEllipse(cut, 0.62f, 0.39f, 0.10f, 0.10f);      // face buttons
                g.FillEllipse(cut, 0.74f, 0.29f, 0.10f, 0.10f);
            }
            g.Restore(state);

            if (withCursor)
            {
                state = g.Save();
                g.TranslateTransform(0.50f, 0.47f);
                g.ScaleTransform(0.50f, 0.50f);
                using var cursor = CursorPath();
                using var outline = new Pen(Color.FromArgb(15, 45, 95), 0.13f) { LineJoin = LineJoin.Round };
                g.DrawPath(outline, cursor);
                g.FillPath(Brushes.White, cursor);
                g.Restore(state);
            }
            return bmp;
        }

        // ── Tray icon ───────────────────────────────────────────────────────

        /// <summary>
        /// Gamepad silhouette in <paramref name="body"/> (the mapping state colour)
        /// with the base-mode letter on it. No tile, so it sits on any taskbar.
        /// </summary>
        internal static Bitmap RenderTray(int size, Color body, string letter)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            Prepare(g, size);

            using (var pad = GamepadPath())
            using (var fill = new SolidBrush(body))
            using (var edge = new Pen(Color.FromArgb(210, Color.White), 0.07f) { LineJoin = LineJoin.Round })
            {
                // Stroke first, fill second: the path is three overlapping figures,
                // and filling afterwards hides the strokes that fall inside the pad,
                // leaving only the outer half of the outline.
                g.DrawPath(edge, pad);
                g.FillPath(fill, pad);
            }

            if (!string.IsNullOrEmpty(letter))
            {
                // Text is drawn unscaled so the font hinter works in real pixels.
                g.ResetTransform();
                using var font = new Font("Segoe UI", size * 0.56f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var format = new StringFormat(StringFormat.GenericTypographic)
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                };
                g.DrawString(letter, font, Brushes.White, new RectangleF(0, size * 0.12f, size, size * 0.58f), format);
            }
            return bmp;
        }

        // ── Conversion ──────────────────────────────────────────────────────

        /// <summary>Turn a bitmap into an Icon that owns its own handle.</summary>
        internal static Icon ToIcon(Bitmap bmp)
        {
            IntPtr handle = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(handle);
                return (Icon)temp.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        internal static Icon CreateAppIcon(int size)
        {
            using var bmp = RenderApp(size);
            return ToIcon(bmp);
        }

        internal static Icon CreateTrayIcon(int size, Color body, string letter)
        {
            using var bmp = RenderTray(size, body, letter);
            return ToIcon(bmp);
        }

        /// <summary>
        /// Write the application icon as a multi-size .ico. This is how the
        /// checked-in JoyGlide.ico (the executable's icon) is produced; rerun it
        /// after changing <see cref="RenderApp"/> so the two stay in step.
        /// </summary>
        internal static void SaveIco(Stream output)
        {
            var images = new byte[IcoSizes.Length][];
            for (int i = 0; i < IcoSizes.Length; i++)
            {
                using var bmp = RenderApp(IcoSizes[i]);
                images[i] = IcoSizes[i] >= 256 ? EncodePng(bmp) : EncodeDib(bmp);
            }

            using var w = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
            w.Write((ushort)0);                 // reserved
            w.Write((ushort)1);                 // type: icon
            w.Write((ushort)IcoSizes.Length);
            int offset = 6 + 16 * IcoSizes.Length;
            for (int i = 0; i < IcoSizes.Length; i++)
            {
                byte dim = (byte)(IcoSizes[i] >= 256 ? 0 : IcoSizes[i]);   // 0 means 256
                w.Write(dim); w.Write(dim);
                w.Write((byte)0);               // palette size
                w.Write((byte)0);               // reserved
                w.Write((ushort)1);             // colour planes
                w.Write((ushort)32);            // bits per pixel
                w.Write(images[i].Length);
                w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var image in images) w.Write(image);
        }

        private static byte[] EncodePng(Bitmap bmp)
        {
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }

        /// <summary>32-bit BGRA DIB plus an (all-zero) AND mask, as .ico entries below 256 px expect.</summary>
        private static byte[] EncodeDib(Bitmap bmp)
        {
            int size = bmp.Width;
            int maskStride = ((size + 31) / 32) * 4;
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(40);                        // BITMAPINFOHEADER size
            w.Write(size);
            w.Write(size * 2);                  // colour rows + mask rows
            w.Write((ushort)1);
            w.Write((ushort)32);
            w.Write(0);                         // BI_RGB
            w.Write(size * size * 4 + maskStride * size);
            w.Write(0); w.Write(0); w.Write(0); w.Write(0);

            var data = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[size * 4];
                for (int y = size - 1; y >= 0; y--)   // DIB rows are bottom-up
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    w.Write(row);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            w.Write(new byte[maskStride * size]);
            w.Flush();
            return ms.ToArray();
        }
    }
}
