// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Penda {
    internal static class BuildIcon {
        static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        [STAThread]
        static int Main(string[] args) {
            if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0])) {
                Console.Error.WriteLine("Usage: BuildIcon.exe <new-icon.ico>");
                return 2;
            }
            try {
                var art = NeutralArt.Icon();
                var frames = new byte[Sizes.Length][];
                for (int i = 0; i < frames.Length; i++) {
                    int size = Sizes[i];
                    byte[] pixels = Render(art, size);
                    frames[i] = size < 128 ? Dib(pixels, size) : Png(pixels, size);
                }
                using (var output = new BinaryWriter(new FileStream(args[0], FileMode.CreateNew,
                                                                  FileAccess.Write, FileShare.None))) {
                    output.Write((ushort)0);
                    output.Write((ushort)1);
                    output.Write((ushort)frames.Length);
                    int offset = 6 + 16 * frames.Length;
                    for (int i = 0; i < frames.Length; i++) {
                        byte dimension = Sizes[i] == 256 ? (byte)0 : (byte)Sizes[i];
                        output.Write(dimension);
                        output.Write(dimension);
                        output.Write((ushort)0); // No color table, reserved byte zero.
                        output.Write((ushort)1);
                        output.Write((ushort)32);
                        output.Write(frames[i].Length);
                        output.Write(offset);
                        offset += frames[i].Length;
                    }
                    foreach (byte[] frame in frames) output.Write(frame);
                }
                return 0;
            } catch (Exception e) {
                Console.Error.WriteLine("Icon generation failed: " + e.Message);
                return 1;
            }
        }

        static byte[] Render(ImageSource art, int size) {
            int scale = size <= 32 ? 8 : 4;
            int width = size * scale, samples = scale * scale;
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawImage(art, new Rect(0, 0, width, width));
            var target = new RenderTargetBitmap(width, width, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            var source = new byte[width * width * 4];
            target.CopyPixels(source, width * 4, 0);

            // Average in premultiplied space so transparent samples cannot darken edges.
            // Convert to straight BGRA only once, for the ICO bitmap and PNG encoders.
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++) {
                for (int x = 0; x < size; x++) {
                    int b = 0, g = 0, r = 0, a = 0;
                    for (int dy = 0; dy < scale; dy++) {
                        int pos = ((y * scale + dy) * width + x * scale) * 4;
                        for (int dx = 0; dx < scale; dx++) {
                            b += source[pos++];
                            g += source[pos++];
                            r += source[pos++];
                            a += source[pos++];
                        }
                    }
                    int dest = (y * size + x) * 4;
                    int alpha = (a + samples / 2) / samples;
                    if (alpha == 0) continue;
                    pixels[dest]     = (byte)Math.Min(255, (b * 255 + a / 2) / a);
                    pixels[dest + 1] = (byte)Math.Min(255, (g * 255 + a / 2) / a);
                    pixels[dest + 2] = (byte)Math.Min(255, (r * 255 + a / 2) / a);
                    pixels[dest + 3] = (byte)alpha;
                }
            }
            return pixels;
        }

        static byte[] Dib(byte[] pixels, int size) {
            // ICO bitmaps have bottom-up color rows followed by a DWORD-aligned AND mask.
            int maskStride = ((size + 31) / 32) * 4;
            var mask = new byte[maskStride * size];
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) {
                writer.Write(40); // BITMAPINFOHEADER
                writer.Write(size);
                writer.Write(size * 2);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(0); // BI_RGB
                writer.Write(pixels.Length);
                writer.Write(new byte[16]);
                for (int y = 0; y < size; y++) {
                    int row = (size - y - 1) * size * 4;
                    writer.Write(pixels, row, size * 4);
                    for (int x = 0; x < size; x++)
                        if (pixels[row + 4 * x + 3] == 0)
                            mask[y * maskStride + x / 8] |= (byte)(128 >> (x % 8));
                }
                writer.Write(mask);
                return stream.ToArray();
            }
        }

        static byte[] Png(byte[] pixels, int size) {
            var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32,
                                             null, pixels, size * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream()) {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }
    }
}
