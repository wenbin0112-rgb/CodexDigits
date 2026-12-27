using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows.Forms;

namespace CodexDigits
{
    internal static class Digits
    {
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int metric);

        internal static int PixelSize { get { return Math.Max(16, GetSystemMetrics(49)); } }
        internal static bool LightTheme()
        {
            try {
                return Convert.ToInt32(Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "SystemUsesLightTheme", 1)) != 0;
            } catch { return true; }
        }

        public static Color Ink(bool light, int used)
        {
            if (SystemInformation.HighContrast) return SystemColors.WindowText;
            if (used >= 90) return light ? Color.FromArgb(177, 25, 41) : Color.FromArgb(255, 140, 135);
            if (used >= 75) return light ? Color.FromArgb(151, 70, 0) : Color.FromArgb(255, 205, 104);
            return light ? Color.FromArgb(13, 32, 54) : Color.FromArgb(248, 251, 255);
        }

        public static Bitmap Render(int size, int? number, Color ink)
        {
            var image = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(image))
            using (var brush = new SolidBrush(ink)) {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (number == null) {
                    int h = Math.Max(2, size / 8);
                    g.FillRectangle(brush, size / 5, (size-h)/2, size - 2*(size/5), h);
                    return image;
                }
                // Scale the actual glyph outlines to the available pixels, without a badge or background.
                string s = number.Value == -1 ? "%" : number.Value.ToString(CultureInfo.InvariantCulture);
                using (var font = new FontFamily("Segoe UI"))
                using (var path = new GraphicsPath()) {
                    path.AddString(s, font, (int)FontStyle.Bold, 128f, new PointF(0,0), StringFormat.GenericTypographic);
                    RectangleF b = path.GetBounds();
                    float margin = Math.Max(1, (float)Math.Round(size * 0.055));
                    float width = size - 2 * margin;
                    float height = size - 2 * margin;
                    if (s.Length == 1) width = Math.Min(width, height*b.Width/b.Height);
                    else if (s.Length == 3) height = (float)Math.Round(height*0.77f);
                    else height = (float)Math.Round(height*0.93f);
                    float sx = width / b.Width, sy = height / b.Height;
                    using (var transform = new Matrix(sx,0,0,sy,
                        (size-width)*0.5f - b.Left*sx - 0.5f, (size-height)*0.5f - b.Top*sy - 0.5f))
                        path.Transform(transform);
                    g.FillPath(brush, path);
                }
            }
            return image;
        }
    }
}
