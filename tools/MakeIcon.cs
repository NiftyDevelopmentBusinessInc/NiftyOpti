// SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class MakeIcon
{
    [STAThread]
    static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var source = LoadLogo(args[0]);
        File.WriteAllBytes(Path.ChangeExtension(args[1], ".png"), Render(source, 512));
        using (var output = new BinaryWriter(File.Create(args[1])))
        {
            output.Write((short)0);
            output.Write((short)1);
            output.Write((short)sizes.Length);
            long offset = 6 + 16 * sizes.Length;
            foreach (int side in sizes)
            {
                var bytes = Render(source, side);
                output.Write((byte)side);
                output.Write((byte)side);
                output.Write((short)0);
                output.Write((short)1);
                output.Write((short)32);
                output.Write(bytes.Length);
                output.Write((int)offset);
                long next = output.BaseStream.Position;
                output.BaseStream.Position = offset;
                output.Write(bytes);
                offset += bytes.Length;
                output.BaseStream.Position = next;
            }
        }
    }

    static FrameworkElement LoadLogo(string path)
    {
        if (Path.GetExtension(path).Equals(".xaml", StringComparison.OrdinalIgnoreCase))
            return (FrameworkElement)XamlReader.Parse(File.ReadAllText(path));
        using (var stream = File.OpenRead(path))
        {
            var png = new PngBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var frame = png.Frames[0];
            if (frame.PixelWidth != frame.PixelHeight)
                throw new InvalidDataException("Le logo PNG doit être carré.");
            var control = new System.Windows.Controls.Image { Source = frame, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(control, BitmapScalingMode.HighQuality);
            return control;
        }
    }

    static byte[] Render(FrameworkElement logo, int side)
    {
        logo.Measure(new Size(side, side));
        logo.Arrange(new Rect(0, 0, side, side));
        logo.UpdateLayout();
        var image = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        image.Render(logo);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var stream = new MemoryStream())
        {
            png.Save(stream);
            return stream.ToArray();
        }
    }
}
