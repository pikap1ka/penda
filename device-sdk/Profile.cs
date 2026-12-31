// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for licensing and component scope.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Penda.Contracts;

namespace Penda.Device
{
    // A successful parse gives the decoder a complete, immutable report layout.
    internal sealed class Profile
    {
        internal readonly DeviceInfo Device;
        internal readonly int ReportId, FlagsOffset, AllowedMask;
        internal readonly int ContactMask, Button1Mask, Button2Mask, EraserMask;
        internal readonly int TiltXOffset, TiltYOffset, RotationOffset;
        internal readonly PenFeatures Features;
        internal readonly Axis X, Y, Pressure;

        internal struct Axis
        {
            internal readonly int Offset, Min, Max;

            internal Axis(int offset, int min, int max)
            {
                Offset = offset;
                Min = min;
                Max = max;
            }

            internal bool Read(byte[] report, out double normalized)
            {
                int raw = report[Offset] | (report[Offset + 1] << 8);
                normalized = (double)(raw - Min) / (Max - Min);
                return raw >= Min && raw <= Max;
            }
        }

        internal Profile(Stream stream)
        {
            Fields fields = new Fields(stream);
            int vendor = fields.Number("Vendor", 1, 65535);
            int product = fields.Number("Product", 0, 65535);
            int page = fields.Number("Page", 13, 13);
            int usage = fields.Number("Usage", 1, 2);
            int length = fields.Number("Length", 8, 1024);
            Device = new DeviceInfo(vendor, product, page, usage, length);
            ReportId = fields.Number("ReportId", 0, 255);

            fields.ReserveReportId(length);
            FlagsOffset = fields.Offset("FlagsOffset", 1, false);
            ContactMask = fields.Bit("ContactBit", false);
            Button1Mask = fields.Bit("Button1Bit", true);
            Button2Mask = fields.Bit("Button2Bit", true);
            EraserMask = fields.Bit("EraserBit", true);
            AllowedMask = ContactMask | Button1Mask | Button2Mask | EraserMask;
            X = fields.ReadAxis("X");
            Y = fields.ReadAxis("Y");
            Pressure = fields.ReadAxis("Pressure");
            TiltXOffset = fields.Offset("TiltXOffset", 1, true);
            TiltYOffset = fields.Offset("TiltYOffset", 1, true);
            RotationOffset = fields.Offset("RotationOffset", 2, true);
            if ((TiltXOffset < 0) != (TiltYOffset < 0))
                throw new InvalidDataException("TiltXOffset 与 TiltYOffset 必须同时设置或同时为 none。");
            fields.RejectUnknown();

            if (Button1Mask != 0 || Button2Mask != 0) Features |= PenFeatures.Buttons;
            if (EraserMask != 0) Features |= PenFeatures.Eraser;
            if (TiltXOffset >= 0) Features |= PenFeatures.Tilt;
            if (RotationOffset >= 0) Features |= PenFeatures.Rotation;
        }

        private sealed class Fields
        {
            private const int MaxBytes = 8192;
            private readonly Dictionary<string, string> values =
                new Dictionary<string, string>(StringComparer.Ordinal);
            private string[] bytes;
            private readonly string[] bits = new string[8];

            internal Fields(Stream stream)
            {
                if (!stream.CanRead) throw new InvalidDataException("配置流不可读。");
                byte[] data = new byte[MaxBytes + 1];
                int count = 0;
                while (count <= MaxBytes)
                {
                    int n = stream.Read(data, count, data.Length - count);
                    if (n == 0) break;
                    count += n;
                }
                if (count > MaxBytes) throw new InvalidDataException("配置超过 8192 字节。");
                string text;
                try { text = new UTF8Encoding(false, true).GetString(data, 0, count); }
                catch (DecoderFallbackException ex)
                {
                    throw new InvalidDataException("配置必须保存为 UTF-8。", ex);
                }
                if (text.StartsWith("\uFEFF", StringComparison.Ordinal)) text = text.Substring(1);
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim(' ', '\t');
                    foreach (char c in line)
                    {
                        UnicodeCategory category = Char.GetUnicodeCategory(c);
                        if ((Char.IsControl(c) && c != '\t') || category == UnicodeCategory.Format ||
                            category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator)
                            throw new InvalidDataException("第 " + (i + 1) + " 行含有不支持的控制字符。");
                    }
                    if (line.Length == 0 || line[0] == '#') continue;
                    int separator = line.IndexOf('=');
                    if (separator <= 0 || separator != line.LastIndexOf('='))
                        throw new InvalidDataException("第 " + (i + 1) + " 行应为 字段=值。");
                    string key = line.Substring(0, separator).TrimEnd(' ', '\t');
                    string value = line.Substring(separator + 1).TrimStart(' ', '\t');
                    if (key.Length > 32 || value.Length == 0)
                        throw new InvalidDataException("第 " + (i + 1) + " 行的字段或值无效。");
                    if (values.ContainsKey(key))
                        throw new InvalidDataException("第 " + (i + 1) + " 行重复设置 " + key + "。");
                    values.Add(key, value);
                }
            }

            internal int Number(string key, int min, int max, bool optional = false)
            {
                string value;
                if (!values.TryGetValue(key, out value))
                    throw new InvalidDataException("缺少字段 " + key + "。");
                values.Remove(key);
                if (optional && value == "none") return -1;
                bool hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
                string digits = hex ? value.Substring(2) : value;
                int number;
                if (digits.Length > (hex ? 4 : 5) ||
                    !Int32.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                                    CultureInfo.InvariantCulture, out number) ||
                    number < min || number > max)
                {
                    if (min == max) throw new InvalidDataException(key + " 必须为 " + min + "。");
                    throw new InvalidDataException(key + " 需填写 " + min + ".." + max +
                                                   " 的整数" + (optional ? "或 none。" : "。"));
                }
                return number;
            }

            internal void ReserveReportId(int length)
            {
                bytes = new string[length];
                bytes[0] = "ReportId";
            }

            internal int Offset(string key, int width, bool optional)
            {
                int offset = Number(key, 1, bytes.Length - width, optional);
                if (offset < 0) return -1;
                for (int i = offset; i < offset + width; i++)
                {
                    if (bytes[i] != null)
                        throw new InvalidDataException(key + " 与 " + bytes[i] + " 的字节重叠。");
                    bytes[i] = key;
                }
                return offset;
            }

            internal int Bit(string key, bool optional)
            {
                int bit = Number(key, 0, 7, optional);
                if (bit < 0) return 0;
                if (bits[bit] != null)
                    throw new InvalidDataException(key + " 与 " + bits[bit] + " 的位号冲突。");
                bits[bit] = key;
                return 1 << bit;
            }

            internal Axis ReadAxis(string name)
            {
                int offset = Offset(name + "Offset", 2, false);
                int min = Number(name + "Min", 0, 65534);
                int max = Number(name + "Max", min + 1, 65535);
                return new Axis(offset, min, max);
            }

            internal void RejectUnknown()
            {
                foreach (string key in values.Keys)
                    throw new InvalidDataException("无法识别字段 " + key + "。");
            }
        }
    }
}
