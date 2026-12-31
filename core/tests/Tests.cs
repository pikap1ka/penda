// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Penda.Contracts;
using Penda.Core;

internal static partial class Tests {
    static string Output = AppDomain.CurrentDomain.BaseDirectory;
    static Func<string, Stream> provider;
    static readonly List<Stream> opened = new List<Stream>();
    static bool light, studio;

    static void Check(bool ok, string name) {
        if (!ok) throw new Exception(name);
    }
    static void Equal(double actual, double expected, string name) {
        Check(Math.Abs(actual - expected) < 1e-12, name + ": " + actual + " != " + expected);
    }
    static void Throws<T>(Action action) where T : Exception {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    static IPenCore Open() {
        IPenCore core = new Engine();
        core.Initialize(Api.Offline, provider);
        return core;
    }

    sealed class Chunks : Stream {
        readonly byte[] data;
        readonly int chunk;
        public int BytesRead;
        public bool Closed, Fail;
        public Chunks(byte[] data, int chunk) { this.data = data; this.chunk = chunk; }
        public override bool CanRead { get { return !Closed; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int offset, int count) { throw new NotSupportedException(); }
        public override int Read(byte[] b, int offset, int count) {
            Check(!Closed, "Read after close");
            if (Fail && BytesRead > 0) throw new IOException("Synthetic read failure");
            int n = Math.Min(Math.Min(chunk, count), data.Length - BytesRead);
            Buffer.BlockCopy(data, BytesRead, b, offset, n);
            BytesRead += n;
            return n;
        }
        protected override void Dispose(bool disposing) { Closed = true; base.Dispose(disposing); }
    }

    // Stop at the next bank so even valid CSV cases leave the shared cache empty.
    static int NylonCase(Engine core, string label, byte[] bytes, int chunk, bool valid) {
        var stream = new Chunks(bytes, chunk);
        bool next = false;
        Throws<InvalidDataException>(() => core.Initialize(Api.Offline, name => {
            if (name == "Nylon.csv") return stream;
            Check(name == "SoftContacts.pcm" && stream.Closed, "Nylon release " + label);
            next = true;
            return null;
        }));
        Check(next == valid && stream.Closed, "Nylon validation " + label);
        Check(stream.BytesRead <= 65537 && (!valid || stream.BytesRead == bytes.Length), "Nylon bytes " + label);
        return stream.BytesRead;
    }

    static void NylonLimits(Engine core) {
        string row = "0,+1000," + String.Join(",", Array.ConvertAll(new int[94], n => "1"));
        string[] rows = Array.ConvertAll(new int[120], n => row);
        string plain = String.Join("\n", rows);
        string rest = plain.Substring(row.Length);
        var utf = Encoding.UTF8;
        NylonCase(core, "no final newline", utf.GetBytes(plain), 13, true);
        NylonCase(core, "LF", utf.GetBytes(plain + "\n"), 7, true);
        string wide = row.PadRight(1024) + rest;
        NylonCase(core, "CRLF, split BOM", utf.GetBytes("\uFEFF" + wide.Replace("\n", "\r\n") + "\r\n"), 1, true);
        NylonCase(core, "characters vs bytes", Encoding.Unicode.GetBytes("\uFEFF" + wide), 3, true);
        NylonCase(core, "1025 chars", utf.GetBytes(row.PadRight(1025) + rest), 11, false);
        int consumed = NylonCase(core, "long line", utf.GetBytes(new string('1', 8192)), 1, false);
        Check(consumed == 1025, "Stop immediately at the first extra character");

        for (int i = 0; i < rows.Length; i++) rows[i] = row.PadRight(542);
        string padded = "\uFEFF" + String.Join("\n", rows);
        string exact = padded.PadRight(padded.Length + 65536 - utf.GetByteCount(padded));
        Check(utf.GetByteCount(exact) == 65536, "Nylon fixture size including BOM");
        NylonCase(core, "65536 bytes", utf.GetBytes(exact), 17, true);
        NylonCase(core, "65537 bytes", utf.GetBytes(exact + " "), 17, false);
        NylonCase(core, "same content without BOM", utf.GetBytes(exact.Substring(1) + " "), 17, true);
        consumed = NylonCase(core, "bounded probe", utf.GetBytes(exact + new string(' ', 1024)), 251, false);
        Check(consumed == 65537, "Only one extra byte to detect overflow");

        foreach (string bad in new[] { "", row.Substring(2), row + ",0", "x" + row, row.Replace("+1000", "1001"),
                                      row.Replace("+1000", "-1"), row.Replace("+1000", "1.0"), row + "\0" })
            NylonCase(core, "invalid row " + bad, utf.GetBytes(bad + rest), 19, false);
        NylonCase(core, "119 rows", utf.GetBytes(rest.Substring(1)), 23, false);
        foreach (string tail in new[] { "\n" + row, "\n\n", "\r\n ", "\nextra", "\r" })
            NylonCase(core, "extra content " + tail, utf.GetBytes(plain + tail), 31, false);
        byte[] truncated = utf.GetBytes(plain + "\n?");
        truncated[truncated.Length - 1] = 0xE2;
        NylonCase(core, "truncated UTF-8", truncated, 5, false);
        var broken = new Chunks(utf.GetBytes(plain), 4) { Fail = true };
        Throws<IOException>(() => core.Initialize(Api.Offline, name => broken));
        Check(broken.Closed, "Release on read error");
        NylonCase(core, "retry", utf.GetBytes(plain), 1, true);
    }

    static void Lifecycle() {
        var assembly = typeof(Engine).Assembly;
        Check(assembly.GetName().Name == "Penda.Core" &&
              assembly.GetName().Version.ToString() == "2.0.0.0", "Assembly identity");
        Check(assembly.GetExportedTypes().Length == 1 &&
              assembly.GetType(Api.Entry) == typeof(Engine), "Entry point");
        Check(typeof(IPenCore).Assembly != assembly, "Separate contract");
        Check(assembly.GetManifestResourceNames().Length == 0, "No embedded banks");
        using (var failing = new Engine()) {
            var empty = new MemoryStream();
            Throws<InvalidDataException>(() => failing.Initialize(Api.Offline, name => empty));
            Check(!empty.CanRead, "Releases invalid stream");
        }
        IPenCore fresh = new Engine();
        Check(fresh.ApiVersion == 2 &&
              fresh.Id == (studio ? "Penda Core 2.1 Studio" : "Penda Core 2.0.0" + (light ? " Light" : "")), "Core identity");
        Throws<InvalidOperationException>(() => fresh.Process(default(PenFrame)));
        Throws<InvalidOperationException>(() => fresh.MapPressure(.1));
        Throws<ArgumentException>(() => fresh.Initialize(-2));
        Throws<ArgumentException>(() => fresh.Initialize(4));
        fresh.Dispose();
        fresh.Dispose();
        Throws<InvalidOperationException>(() => fresh.Initialize(Api.Offline));

        using (var core = new Engine()) {
            NylonLimits(core);
            core.Initialize(Api.Offline, provider);
            Throws<InvalidOperationException>(() => core.Initialize(Api.Offline));
            Throws<ArgumentException>(() => core.Render(null));
            Throws<ArgumentException>(() => core.Render(new short[3]));
            Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true) { ReleaseLag = -1 }));
            Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true) { ReleaseLag = 101 }));
            Throws<ArgumentException>(() => core.Render(new short[0]));
            foreach (var s in new[] {
                new Parameters(-1,1,0,50,50), new Parameters(studio ? 12 : 7,1,0,50,50),
                new Parameters(0,1,-1,50,50), new Parameters(0,1,50,50,50),
                new Parameters(0,1,0,4,50), new Parameters(0,1,0,96,50),
                new Parameters(0,1,0,50,4), new Parameters(0,1,0,50,96)
            }) Throws<ArgumentException>(() => core.Update(s));
            foreach (double n in new[] { -1, 1.01, Double.NaN, Double.PositiveInfinity, Double.NegativeInfinity }) {
                Throws<ArgumentException>(() => core.Update(new Parameters(0,n,0,50,50)));
                Throws<ArgumentException>(() => core.Update(new Parameters(0,1,0,50,50,n,1)));
                Throws<ArgumentException>(() => core.Update(new Parameters(0,1,0,50,50,1,n)));
                Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true) { RawPeak = n }));
                if (n != -1) {
                    Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true) { X = n }));
                    Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true) { Y = -n }));
                }
                Throws<ArgumentException>(() => core.MapPressure(n));
                Throws<ArgumentException>(() => core.Process(new PenFrame(0,n,1,false)));
                Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,n,true)));
                if (n != 1.01) Throws<ArgumentException>(() => core.Process(new PenFrame(n,1,1,true)));
            }
            var block = new short[] { 1, 2, 3, 4 };
            core.Render(block);
            Check(block[0] == 0 && block[1] == 0 && block[2] == 0, "Initial silence");
            Check(core.Process(new PenFrame(.01,0,1,true)).Strike, "Stationary landing");
            Check(core.Process(new PenFrame(.01,1,1,true)).Active, "Equal timestamps");
            Throws<ArgumentException>(() => core.Process(new PenFrame(0,1,1,true)));
            block = new short[882];
            core.Render(block);
            Check(core.TotalSound == 1, "Default volume");
            core.Stop();
            core.Stop();
            for (int i = 0; i < 20; i++) core.Render(block);
            Check(Array.TrueForAll(block, x => x == 0), "Stop decay");
            Check(core.Process(new PenFrame(0,1,1,true)).Active, "Reconnect");
            core.Update(new Parameters(3,0,0,50,50));
            for (int i = 0; i < 20; i++) core.Render(block);
            Check(Array.TrueForAll(block, x => x == 0), "Volume update before next frame");
            Check(!core.Process(new PenFrame(0,1,1,true)).Active, "Muted");
            core.Update(new Parameters(3,1,10,25,60));
            Check(!core.Process(new PenFrame(0,1,.1,true)).Active, "Threshold");
            Check(core.Process(new PenFrame(0,1,.1,false)).Active, "Pointer bypass");
            core.Update(new Parameters(3,1,0,50,50));
            core.Render(block);
            Check(Array.Exists(block, x => x != 0), "Reconnected audio");
            Check(!core.Failed && core.Status.Length > 0 && core.Report().Length > 0, "Status");
        }
    }

    static void Curves() {
        using (var core = Open()) {
            using (var csv = new StreamWriter(Path.Combine(Output, "curve.csv"))) {
                csv.WriteLine("raw,mapped");
                for (int i = 0; i <= 100; i++)
                    csv.WriteLine("{0:F2},{1:R}", i / 100.0, core.MapPressure(i / 100.0));
            }
            foreach (var s in new[] {
                new Parameters(3,.55,0,50,50), new Parameters(3,.55,0,25,60),
                new Parameters(3,.55,7,15,32), new Parameters(3,.55,4,5,95),
                new Parameters(3,.55,94,95,5), new Parameters(3,.55,25,50,50)
            }) {
                core.Stop();
                core.Update(s);
                Equal(core.MapPressure(s.StartX / 100.0), 0, "Start");
                Equal(core.MapPressure(s.X / 100.0), s.Y / 100.0, "Control point");
                Equal(core.MapPressure(1), 1, "Maximum");
                double prior = 0;
                for (int i = 0; i <= 1000; i++) {
                    double raw = i / 1000.0;
                    double mapped = core.MapPressure(raw);
                    Check(mapped >= prior && mapped <= 1, "Monotone");
                    prior = mapped;
                    if (i <= s.StartX * 10) Equal(mapped, 0, "Dead zone");
                    double a = s.Y * (100 - s.X) * (raw - s.StartX / 100.0);
                    double b = (100 - s.Y) * (s.X - s.StartX) * (1 - raw);
                    if (i > s.StartX * 10) {
                        if (light && i < Math.Min(250, 10 * s.X)) Check(mapped > a / (a+b), "Boost");
                        else Equal(mapped, a / (a+b), "Base curve");
                    }
                    var state = core.Process(new PenFrame(i,.57,raw,true));
                    Equal(state.Pressure, mapped, "Single mapping");
                    Equal(core.Process(new PenFrame(i,.57,raw,false)).Pressure, raw, "Pointer");
                }
            }
            Check(core.TotalWrites == 0, "Queries do not render");
        }
    }

    static string Digest(byte[] data) {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
    }

    static void Presets() {
        var unique = new HashSet<string>();
        using (var core = Open()) {
            for (int slot = 0; slot < 7; slot++) {
                core.Update(new Parameters(slot,.55,0,50,50));
                core.Process(new PenFrame(0,.57,.5,true));
                var block = new short[4410];
                core.Render(block);
                byte[] data = new byte[2 * block.Length];
                Buffer.BlockCopy(block,0,data,0,data.Length);
                Check(unique.Add(Digest(data)) && core.TotalSound == slot + 1, "Preset " + slot);
            }
        }
    }

    static bool Silent(short[] block) {
        return Array.TrueForAll(block, n => n == 0);
    }

    static short[] Tap(int slot, double x, double y, double space, bool hardware, double peak) {
        using (var core = Open()) {
            core.Update(new Parameters(slot, .55, 0, 25, 60, .7, space));
            var state = core.Process(new PenFrame(0, 0, .25, true) {
                X = x, Y = y, RawPeak = peak, Hardware = hardware, Released = hardware
            });
            Equal(state.Pressure, .60, "Continuous mapping independent of peak");
            Check(state.Active && state.Strike, "Stationary contact");
            core.Process(new PenFrame(1, 0, 0, true) { X = -x, Y = -y });
            var block = new short[8820];
            core.Render(block);
            Check(!Silent(block), "Contact and release");
            return block;
        }
    }

    static void Landings() {
        var unique = new HashSet<string>();
        for (int slot = 0; slot < 7; slot++) {
            short[] a = Tap(slot, 1, .5, 1, true, .25);
            short[] b = Tap(slot, -1, .5, 1, false, .6);
            short[] c = Tap(slot, -1, -.8, 0, true, .25);
            long left = 0, right = 0;
            for (int i = 0; i < a.Length; i += 2) {
                Check(a[i] == b[i+1] && a[i+1] == b[i], "Peak mapping / mirrored stereo");
                Check(c[i] == c[i+1], "Space disabled");
                left += a[i]*a[i];
                right += a[i+1]*a[i+1];
            }
            Check(right > left, "Tail retains last position");
            var bytes = new byte[a.Length * 2];
            Buffer.BlockCopy(a,0,bytes,0,bytes.Length);
            Check(unique.Add(Digest(bytes)), "Unique contact " + slot);
        }
        var soft = new PenFrame(0,0,.35,true) { Confirmed = false };
        var block = new short[882];
        using (var core = Open()) {
            Check(core.Process(soft).Strike, "Accepted soft onset");
            core.Render(block);
            Check(Silent(block), "Waiting for confirmation");
            core.Update(new Parameters(3,.55,0,50,50));
            core.Render(block);
            Check(!Silent(block), "18 ms onset window");
            for (int i = 0; i < 24; i++) core.Render(block);
            core.Update(new Parameters(4,.55,0,50,50));
            core.Render(block);
            Check(Silent(block), "No retrigger on update");
        }
        for (int path = 0; path < 4; path++) using (var core = Open()) {
            core.Process(soft);
            if (path == 0) core.CancelLanding();
            if (path == 1) core.Stop();
            if (path == 2) {
                var state = core.Process(new PenFrame(3,1,1,true) { Blocked = true });
                Check(!state.Active && !state.Strike, "Blocked input");
            }
            if (path == 3) core.Process(new PenFrame(101,0,0,true));
            for (int i = 0; i < 12; i++) {
                core.Render(block);
                Check(Silent(block), "Cancelled or expired onset " + path);
            }
        }
        using (var core = Open()) {
            var tap = new PenFrame(0,0,.5,true) { Released = true };
            Check(core.Process(tap).Strike, "Complete short tap");
            Check(!core.Process(new PenFrame(31.9,0,.5,true) { Released = true }).Strike, "Debounce");
            Check(core.Process(new PenFrame(64,0,.5,true) { Released = true }).Strike, "Next tap");
            core.Stop();
            core.Process(new PenFrame(40,0,.5,true) { Released = true, ReleaseLag = 18 });
            Check(core.Process(new PenFrame(54,0,.5,true)).Strike, "Release lag");
        }
        using (var core = Open()) {
            core.Update(new Parameters(3,.55,25,50,50));
            Check(!core.Process(new PenFrame(0,0,.2,true)).Strike, "Below threshold");
            Check(!core.Process(new PenFrame(32,0,.6,true)).Strike, "Late pressure increase");
            core.Stop();
            core.Update(new Parameters(3,.55,0,50,50,0,1));
            Check(!core.Process(new PenFrame(0,0,.6,true)).Active, "No contact sound");
        }
    }

    static void SaveWave(string name, byte[] data) {
        using (var writer = new BinaryWriter(File.Create(Path.Combine(Output, name + ".wav")))) {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + data.Length);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)Api.Channels);
            writer.Write(Api.Rate);
            writer.Write(Api.Rate * 2 * Api.Channels);
            writer.Write((short)(2 * Api.Channels));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(data.Length);
            writer.Write(data);
        }
    }

    static string RunCase(string[] row, double expected, bool save) {
        string name = row[0];
        double raw = Double.Parse(row[1]), speed = Double.Parse(row[2]);
        var s = new Parameters(Int32.Parse(row[4]),Double.Parse(row[3]),Int32.Parse(row[5]),
                               Int32.Parse(row[6]),Int32.Parse(row[7]),Double.Parse(row[11]),Double.Parse(row[12]));
        double x = Double.Parse(row[13]), y = Double.Parse(row[14]);
        bool hasPressure = row[8] == "1";
        int blocks = Int32.Parse(row[9]), ms = Int32.Parse(row[10]);
        Check(blocks == 100 && ms == 10 && speed == .57 && s.Volume == .55 && s.Slot == 3, "Fixture");
        var block = new short[Api.Rate * Api.Channels * ms / 1000];
        var data = new byte[blocks * block.Length * 2];
        long sum = 0;
        int peak = 0;
        using (var core = Open()) {
            core.Update(s);
            var state = new OutputState();
            for (int i = 0; i < blocks; i++) {
                state = core.Process(new PenFrame(i * ms,speed,raw,hasPressure) { X = x, Y = y });
                Check(state.Strike == (i == 0 && expected > 0), "Single strike " + name);
                Equal(state.Pressure, expected, name);
                Check(state.Active == (expected > 0), "Active " + name);
                core.Render(block);
                Buffer.BlockCopy(block,0,data,i * block.Length * 2,block.Length * 2);
                foreach (int sample in block) {
                    sum += sample * sample;
                    peak = Math.Max(peak,Math.Abs(sample));
                }
            }
            Check(core.TotalWrites == blocks && core.TotalSound == (state.Active ? blocks : 0), "Counts");
            Check((sum > 0) == state.Active && peak < 32767, "PCM");
            double rms = Math.Sqrt(sum / (double)(data.Length / 2));
            if (save) SaveWave(name,data);
            return String.Format("{0},{1},{2:R},{3},{4:F6},{5:F4},{6},{7},{8},{9}",
                name,raw,state.Pressure,state.Active,rms,20 * Math.Log10(rms / 32768.0),
                peak,core.TotalWrites,core.TotalSound,Digest(data));
        }
    }

    static void Frames(string path) {
        var cases = new Dictionary<string,double> {
            { "lift", 0 }, { "light", light ? .172 : .10 }, { "medium", .50 },
            { "heavy", .90 }, { "curve", .60 }, { "pointer", .42 }
        };
        using (var csv = new StreamWriter(Path.Combine(Output,"metrics.csv"))) {
            csv.WriteLine("case,raw,pressure,active,rms,dbfs,peak,writes,sound,sha256");
            string[] lines = File.ReadAllLines(path);
            for (int i = 1; i < lines.Length; i++) {
                string[] row = lines[i].Split(',');
                double expected = cases[row[0]];
                cases.Remove(row[0]);
                string result = RunCase(row,expected,true);
                Check(result == RunCase(row,expected,false), "Replay " + row[0]);
                csv.WriteLine(result);
            }
            Check(cases.Count == 0, "Missing rows");
        }
    }

    public static int Main(string[] args) {
        try {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            light = args[1] == "light";
            studio = args[1] == "studio";
            if (args.Length > 2) {
                Output = Path.GetFullPath(args[2]);
                Directory.CreateDirectory(Output);
            }
            if (args.Length > 3) {
                provider = delegate(string name) {
                    if (name != "Honey.pcm" && name != "Nylon.csv" && name != "SoftContacts.pcm")
                        throw new InvalidDataException("Unexpected stream");
                    var stream = File.OpenRead(Path.Combine(args[3], name));
                    opened.Add(stream);
                    return stream;
                };
            }
            Lifecycle();
            Curves();
            Presets();
            Landings();
            Sdk();
            Frames(args[0]);
            Check(opened.Count == (provider == null ? 0 : 3), "Bank cache");
            foreach (var stream in opened) Check(!stream.CanRead, "Closed stream");
            Console.WriteLine("PASS: " + args[1] + " (offline)");
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
