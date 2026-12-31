// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for licensing and component scope.
using System;
using System.IO;
using System.Text;
using Penda.Contracts;
using Decoder = Penda.Device.Decoder;

internal static class DeviceTest
{
    private static int checks;
    private static readonly DeviceInfo Example = new DeviceInfo(0xFA01, 1, 13, 2, 12);
    private static readonly byte[] Report =
        { 7, 15, 0x88, 0x13, 0x10, 0x27, 0xFF, 0x0F, 0xA6, 90, 0x67, 1 };

    private sealed class ChunkStream : MemoryStream
    {
        internal int ReadBytes;
        internal ChunkStream(byte[] data) : base(data, false) { }
        public override bool CanSeek { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = base.Read(buffer, offset, Math.Min(17, count));
            ReadBytes += n;
            return n;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("Failed: " + name);
        checks++;
    }

    private static void RejectReport(IDeviceAdapter adapter, DeviceInfo device, byte[] data, string name)
    {
        DecodedPen result;
        Check(!adapter.TryDecode(device, data, out result) && result.Equals(default(DecodedPen)), name);
    }

    private static void RejectConfig(byte[] data, string name)
    {
        using (var d = new Decoder())
        using (var stream = new ChunkStream(data))
        {
            bool failed = false;
            try { d.Initialize(stream); }
            catch (InvalidDataException) { failed = true; }
            Check(failed && stream.CanRead && stream.ReadBytes <= 8193 && !d.Supports(Example), name);
            RejectReport(d, Example, Report, "inactive after failure");
        }
    }

    private static void RejectConfig(string text)
    {
        RejectConfig(Encoding.UTF8.GetBytes(text), "bad profile: " + text);
    }

    private static void TestReports(IDeviceAdapter d)
    {
        Check(d.Supports(Example), "supported collection");
        foreach (DeviceInfo other in new[] {
            new DeviceInfo(0xFA00, 1, 13, 2, 12), new DeviceInfo(0xFA01, 0, 13, 2, 12),
            new DeviceInfo(0xFA01, 1, 1, 2, 12), new DeviceInfo(0xFA01, 1, 1, 6, 12),
            new DeviceInfo(0xFA01, 1, 13, 1, 12), new DeviceInfo(0xFA01, 1, 13, 3, 12),
            new DeviceInfo(0xFA01, 1, 13, 2, 13), default(DeviceInfo) })
        {
            Check(!d.Supports(other), "mismatched collection");
            RejectReport(d, other, Report, "mismatched device");
        }
        RejectReport(d, Example, null, "null report");
        RejectReport(d, Example, new byte[0], "empty report");
        RejectReport(d, Example, new byte[11], "short report");
        RejectReport(d, Example, new byte[13], "long report");
        byte[] data = (byte[])Report.Clone();
        DecodedPen result;
        for (int flags = 0; flags < 256; flags++)
        {
            data[1] = (byte)flags;
            if (flags > 15)
            {
                RejectReport(d, Example, data, "reserved bits");
                continue;
            }
            Check(d.TryDecode(Example, data, out result), "flags " + flags);
            Check(result.X == 0.5 && result.Y == 1 && result.Pressure == (flags & 1), "position & contact");
            PenExtras e = result.Extras;
            Check(e.Available == (PenFeatures.Tilt | PenFeatures.Rotation | PenFeatures.Eraser | PenFeatures.Buttons)
                  && e.TiltX == -90 && e.TiltY == 90 && e.Rotation == 359 &&
                  e.Buttons == ((flags >> 1) & 3) && e.Eraser == ((flags & 8) != 0), "extras");
        }
        data = new byte[12];
        data[0] = 7;
        Check(d.TryDecode(Example, data, out result) && result.X == 0 && result.Y == 0 &&
              result.Pressure == 0 && result.Extras.Rotation == 0, "minimum");
        byte[,] invalid = { {0, 8}, {3, 40}, {4, 17}, {7, 16}, {8, 165}, {9, 91}, {10, 104} };
        for (int i = 0; i < invalid.GetLength(0); i++)
        {
            data = (byte[])Report.Clone();
            data[invalid[i, 0]] = invalid[i, 1];
            RejectReport(d, Example, data, "invalid byte at " + invalid[i, 0]);
        }
        data[1] = 0;
        data[7] = 16;
        data[10] = 0;
        RejectReport(d, Example, data, "invalid pressure even while hovering");
    }

    private static void TestCustom(string text)
    {
        string basic = text.Replace("Vendor=0xFA01", "Vendor=222").Replace("Product=1", "Product=0x10")
            .Replace("Usage=2", "Usage=1").Replace("Length=12", "Length=8").Replace("ReportId=7", "ReportId=0")
            .Replace("FlagsOffset=1", "FlagsOffset=7").Replace("ContactBit=0", "ContactBit=7")
            .Replace("Button1Bit=1", "Button1Bit=none").Replace("Button2Bit=2", "Button2Bit=none")
            .Replace("EraserBit=3", "EraserBit=none").Replace("XOffset=2", "XOffset=3")
            .Replace("YOffset=4", "YOffset=5").Replace("PressureOffset=6", "PressureOffset=1")
            .Replace("PressureMin=0", "PressureMin=100").Replace("PressureMax=4095", "PressureMax=300")
            .Replace("TiltXOffset=8", "TiltXOffset=none").Replace("TiltYOffset=9", "TiltYOffset=none")
            .Replace("RotationOffset=10", "RotationOffset=none");
        using (var d = new Decoder())
        {
            using (var s = new ChunkStream(Encoding.UTF8.GetBytes("\uFEFF" + basic)))
            {
                d.Initialize(s);
                Check(s.CanRead, "caller owns stream");
            }
            var device = new DeviceInfo(222, 16, 13, 1, 8);
            Check(!d.Supports(Example) && d.Supports(device), "custom IDs and no fallback");
            byte[] data = { 0, 200, 0, 0x10, 0x27, 0, 0, 128 };
            DecodedPen sample;
            Check(d.TryDecode(device, data, out sample) && sample.X == 1 && sample.Y == 0 &&
                  sample.Pressure == .5 && sample.Extras.Equals(default(PenExtras)), "no extras");
            data[7] = 129;
            RejectReport(d, device, data, "unmapped buttons");
            data[7] = 128;
            data[1] = 99;
            RejectReport(d, device, data, "below configured minimum");
        }
        using (var d = new Decoder())
        using (var s = new MemoryStream(Encoding.UTF8.GetBytes(
            text.Replace("RotationOffset=10", "RotationOffset=none").Replace("Button1Bit=1", "Button1Bit=none"))))
        {
            d.Initialize(s);
            byte[] data = (byte[])Report.Clone();
            data[1] = 5;
            DecodedPen sample;
            Check(d.TryDecode(Example, data, out sample) && sample.Extras.Buttons == 2 &&
                  sample.Extras.Available == (PenFeatures.Buttons | PenFeatures.Tilt | PenFeatures.Eraser)
                  && sample.Extras.Rotation == 0, "partial extras");
        }
    }

    private static void TestInvalid(string text)
    {
        RejectConfig("");
        RejectConfig(new byte[] { 0xC3, 0x28 }, "bad UTF-8");
        RejectConfig(text + "\n#\0");
        RejectConfig(text + "\n#\u202E");
        RejectConfig(text + "\nOther=1");
        RejectConfig(text + "\nPage = 13");
        RejectConfig(text + "\nPage");
        RejectConfig(text + "\n=1");
        RejectConfig(text + "\nExtra=1=2");
        foreach (string line in text.Split('\n'))
            if (line.Length > 0 && line[0] != '#') RejectConfig(text.Replace("\n" + line + "\n", "\n"));
        string[,] errors = {
            {"Page=13", "Page=1"}, {"Usage=2", "Usage=6"}, {"Usage=2", "Usage=0"},
            {"Vendor=0xFA01", "Vendor=0"}, {"Product=1", "Product=65536"}, {"Length=12", "Length=1025"},
            {"Length=12", "Length=7"}, {"Length=12", "Length=11"}, {"ReportId=7", "ReportId=256"},
            {"XOffset=2", "XOffset=0"}, {"XOffset=2", "XOffset=3"}, {"XOffset=2", "XOffset=1"},
            {"ContactBit=0", "ContactBit=none"}, {"Button1Bit=1", "Button1Bit=2"}, {"EraserBit=3", "EraserBit=8"},
            {"TiltXOffset=8", "TiltXOffset=none"}, {"TiltYOffset=9", "TiltYOffset=8"},
            {"RotationOffset=10", "RotationOffset=9"}, {"XMin=0", "XMin=10000"},
            {"YMax=10000", "YMax=0"}, {"PressureMin=0", "PressureMin=-1"}, {"PressureMax=4095", "PressureMax=65536"},
            {"Product=1", "Product=+1"}, {"Product=1", "Product="}, {"Product=1", "Product=1.0"},
            {"Vendor=0xFA01", "Vendor=0x"}, {"Product=1", "Product=1 # note"}, {"Usage=2", "usage=2"}
        };
        for (int i = 0; i < errors.GetLength(0); i++)
            RejectConfig(text.Replace(errors[i, 0], errors[i, 1]));
        string padded = text + "\n#";
        padded += new string(' ', 8192 - Encoding.UTF8.GetByteCount(padded));
        using (var d = new Decoder())
        using (var stream = new ChunkStream(Encoding.UTF8.GetBytes(padded)))
        {
            d.Initialize(stream);
            Check(d.Supports(Example) && stream.ReadBytes == 8192, "size limit accepted");
        }
        RejectConfig(padded + " ");
        RejectConfig(padded + new string(' ', 50000));
    }

    private static void CheckRecovery(IDeviceAdapter d, DeviceInfo device, byte[] valid,
                                      DeviceInfo rejectedDevice, byte[] rejectedReport, string name)
    {
        // Reuse the same output variable so stale fields from the preceding stroke are visible.
        DecodedPen pen;
        Check(d.TryDecode(device, valid, out pen) && pen.X == .25 && pen.Y == .75 && pen.Pressure == .5 &&
              pen.Extras.Available == (PenFeatures.Buttons | PenFeatures.Eraser | PenFeatures.Tilt | PenFeatures.Rotation) &&
              pen.Extras.Buttons == 3 && pen.Extras.Eraser && pen.Extras.TiltX == -90 &&
              pen.Extras.TiltY == 90 && pen.Extras.Rotation == 359, name + " initial stroke");
        Check(!d.TryDecode(rejectedDevice, rejectedReport, out pen), name + " rejected");
        Check(pen.Equals(default(DecodedPen)), name + " cleared output");
        byte[] next = (byte[])valid.Clone();
        next[3] = 2; // Change X so replaying the previous stroke would fail.
        Check(d.TryDecode(device, next, out pen) && pen.X == .5 && pen.Y == .75 && pen.Pressure == .5 &&
              pen.Extras.Buttons == 3 && pen.Extras.Rotation == 359, name + " next stroke");
    }

    private static void TestMaximumLayout(string profile, int flags, int pressure, int rotation)
    {
        var device = new DeviceInfo(0xFA02, 23, 13, 1, 1024);
        var oversized = new DeviceInfo(0xFA02, 23, 13, 1, 1025);
        byte[] valid = new byte[1024];
        valid[0] = 33;
        valid[flags] = 0x8E;
        valid[3] = 1; // X = 256
        valid[5] = 3; // Y = 768
        valid[pressure] = 1;
        valid[pressure + 1] = 2; // 513 of 1026
        valid[8] = 0xA6;
        valid[9] = 90;
        valid[rotation] = 0x67;
        valid[rotation + 1] = 1; // 359 degrees

        byte[] truncated = new byte[1023], extended = new byte[1025];
        Array.Copy(valid, truncated, truncated.Length);
        Array.Copy(valid, extended, valid.Length);
        byte[] invalidTail = (byte[])valid.Clone();
        invalidTail[1023] |= 0x40; // Reserved flag or out-of-range high byte.
        string tail = flags == 1023 ? "flags" : pressure == 1022 ? "pressure" : "rotation";
        using (var d = new Decoder())
        {
            using (var input = new ChunkStream(Encoding.UTF8.GetBytes(profile))) d.Initialize(input);
            Check(d.Supports(device), tail + " at end of 1024-byte report");
            Check(!d.Supports(oversized), tail + " oversized device");
            CheckRecovery(d, device, valid, device, truncated, tail + " truncated report");
            CheckRecovery(d, device, valid, device, extended, tail + " extended report");
            CheckRecovery(d, device, valid, oversized, valid, tail + " oversized device length");
            CheckRecovery(d, device, valid, oversized, extended, tail + " both lengths oversized");
            CheckRecovery(d, device, valid, device, invalidTail, tail + " invalid final byte");
        }
    }

    private static void TestMaximumReport()
    {
        // Synthetic layouts independent of the bundled 12-byte example.
        const string common =
            "Vendor=0xFA02\nProduct=23\nPage=13\nUsage=1\nLength=1024\nReportId=33\n" +
            "ContactBit=7\nButton1Bit=1\nButton2Bit=2\nEraserBit=3\n" +
            "XOffset=2\nXMin=0\nXMax=1024\nYOffset=4\nYMin=0\nYMax=1024\n" +
            "PressureMin=0\nPressureMax=1026\nTiltXOffset=8\nTiltYOffset=9\n";
        const string flags = common + "FlagsOffset=1023\nPressureOffset=6\nRotationOffset=10\n";
        const string pressure = common + "FlagsOffset=1\nPressureOffset=1022\nRotationOffset=10\n";
        const string rotation = common + "FlagsOffset=1\nPressureOffset=6\nRotationOffset=1022\n";
        TestMaximumLayout(flags, 1023, 6, 10);
        TestMaximumLayout(pressure, 1, 1022, 10);
        TestMaximumLayout(rotation, 1, 6, 1022);
        RejectConfig(flags.Replace("Length=1024", "Length=1025"));
        RejectConfig(flags.Replace("FlagsOffset=1023", "FlagsOffset=1024"));
        RejectConfig(pressure.Replace("PressureOffset=1022", "PressureOffset=1023"));
        RejectConfig(rotation.Replace("RotationOffset=1022", "RotationOffset=1023"));
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1)
            {
                using (var d = new Decoder())
                using (var stream = File.OpenRead(args[0])) d.Initialize(stream);
                Console.WriteLine("PASS profile syntax and layout only. No hardware tested.");
                return 0;
            }
            if (args.Length != 2 || args[1] != "--test") throw new ArgumentException("Expected profile path.");
            var assembly = typeof(Decoder).Assembly.GetName();
            Check(assembly.Name == "Penda.Device" && assembly.Version == new Version(1, 0, 0, 0), "assembly");
            IDeviceAdapter adapter = new Decoder();
            Check(adapter.ApiVersion == 1 && !String.IsNullOrWhiteSpace(adapter.Id), "API");
            Check(!adapter.Supports(Example), "before initialization");
            RejectReport(adapter, Example, Report, "before initialization");
            adapter.Initialize(null);
            TestReports(adapter);
            bool rejected = false;
            try { adapter.Initialize(null); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "single initialization");
            adapter.Dispose();
            adapter.Dispose();
            Check(!adapter.Supports(Example), "disposed");
            RejectReport(adapter, Example, Report, "disposed");
            using (var d = new Decoder())
            {
                using (var s = File.OpenRead(args[0])) d.Initialize(s);
                TestReports(d);
            }
            string text = File.ReadAllText(args[0]).Replace("\r\n", "\n").TrimEnd('\n') + "\n";
            TestCustom(text);
            TestInvalid(text);
            TestMaximumReport();
            Console.WriteLine("PASS {0} checks. Synthetic data only.", checks);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
