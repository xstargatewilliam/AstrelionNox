using System;
using System.IO;
using System.IO.Compression;

namespace StarDragon
{
    /// <summary>
    /// Leitor de PNG simples (8 bits, sem entrelaçamento; RGBA, RGB, cinza, cinza+alfa e paleta).
    /// Necessário porque a função de PNG do Unity não funciona pela ponte do BepInEx neste jogo.
    /// Devolve os pixels de cima para baixo, RGBA.
    /// </summary>
    internal static class Png
    {
        public static byte[] Decode(byte[] file, out int width, out int height)
        {
            width = height = 0;
            if (file.Length < 8 || file[0] != 0x89 || file[1] != 'P') throw new InvalidDataException("não é PNG");
            int pos = 8, colorType = 0, bitDepth = 0, interlace = 0;
            byte[] palette = null, trns = null;
            var idat = new MemoryStream();
            while (pos + 8 <= file.Length)
            {
                int len = (file[pos] << 24) | (file[pos + 1] << 16) | (file[pos + 2] << 8) | file[pos + 3];
                string type = System.Text.Encoding.ASCII.GetString(file, pos + 4, 4);
                int data = pos + 8;
                if (type == "IHDR")
                {
                    width = (file[data] << 24) | (file[data + 1] << 16) | (file[data + 2] << 8) | file[data + 3];
                    height = (file[data + 4] << 24) | (file[data + 5] << 16) | (file[data + 6] << 8) | file[data + 7];
                    bitDepth = file[data + 8]; colorType = file[data + 9]; interlace = file[data + 12];
                }
                else if (type == "PLTE") { palette = new byte[len]; Array.Copy(file, data, palette, 0, len); }
                else if (type == "tRNS") { trns = new byte[len]; Array.Copy(file, data, trns, 0, len); }
                else if (type == "IDAT") idat.Write(file, data, len);
                else if (type == "IEND") break;
                pos = data + len + 4;
            }
            if (bitDepth != 8 || interlace != 0) throw new InvalidDataException($"PNG não suportado (bits {bitDepth}, entrelaçado {interlace}); salve como PNG 8 bits RGBA");
            int ch = colorType switch { 6 => 4, 2 => 3, 0 => 1, 4 => 2, 3 => 1, _ => throw new InvalidDataException("tipo de cor " + colorType) };

            idat.Position = 2; // cabeçalho zlib
            var raw = new MemoryStream();
            using (var z = new DeflateStream(idat, CompressionMode.Decompress)) z.CopyTo(raw);
            var src = raw.ToArray();

            int stride = width * ch;
            var cur = new byte[stride];
            var prev = new byte[stride];
            var outp = new byte[width * height * 4];
            int sp = 0;
            for (int y = 0; y < height; y++)
            {
                byte f = src[sp++];
                Array.Copy(src, sp, cur, 0, stride); sp += stride;
                for (int i = 0; i < stride; i++)
                {
                    int a = i >= ch ? cur[i - ch] : 0, b = prev[i], c = i >= ch ? prev[i - ch] : 0;
                    int v = cur[i];
                    switch (f)
                    {
                        case 1: v += a; break;
                        case 2: v += b; break;
                        case 3: v += (a + b) >> 1; break;
                        case 4:
                            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                            v += pa <= pb && pa <= pc ? a : pb <= pc ? b : c; break;
                    }
                    cur[i] = (byte)v;
                }
                for (int x = 0; x < width; x++)
                {
                    int o = (y * width + x) * 4, s = x * ch;
                    switch (colorType)
                    {
                        case 6: outp[o] = cur[s]; outp[o + 1] = cur[s + 1]; outp[o + 2] = cur[s + 2]; outp[o + 3] = cur[s + 3]; break;
                        case 2: outp[o] = cur[s]; outp[o + 1] = cur[s + 1]; outp[o + 2] = cur[s + 2]; outp[o + 3] = 255; break;
                        case 0: outp[o] = outp[o + 1] = outp[o + 2] = cur[s]; outp[o + 3] = 255; break;
                        case 4: outp[o] = outp[o + 1] = outp[o + 2] = cur[s]; outp[o + 3] = cur[s + 1]; break;
                        case 3:
                            int idx = cur[s];
                            outp[o] = palette[idx * 3]; outp[o + 1] = palette[idx * 3 + 1]; outp[o + 2] = palette[idx * 3 + 2];
                            outp[o + 3] = trns != null && idx < trns.Length ? trns[idx] : (byte)255; break;
                    }
                }
                var t = prev; prev = cur; cur = t;
            }
            return outp;
        }
    }
}
