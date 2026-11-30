using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using mk.rdp.doorbell.core;

namespace mk.rdp.doorbell.desktop
{
    // the window and taskbar icon; the DEV copy gets an orange DEV band, like Dev Runner's
    public static class AppIcon
    {
        private const int Size = 64;

        public static ImageSource Create()
        {
            var decoder = new IconBitmapDecoder(new Uri("pack://application:,,,/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var art = decoder.Frames.OrderBy(x => Math.Abs(x.PixelWidth - Size)).First();
            if (!AppPaths.IsDev)
                return art;

            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawImage(art, new Rect(0, 0, Size, Size));

                var band = new Rect(0, 0, Size, Size * 0.42);
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xf9, 0x73, 0x16)), null, band);

                var text = new FormattedText("DEV", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Size * 0.3, Brushes.White, 1);
                context.DrawText(text, new Point((Size - text.Width) / 2, (band.Height - text.Height) / 2));
            }

            var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
