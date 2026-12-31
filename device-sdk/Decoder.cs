// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for licensing and component scope.
using System;
using System.IO;
using System.Reflection;
using Penda.Contracts;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Penda.Device
{
    // The host supplies a top-level pen collection and one complete input report.
    // This module never opens hardware or controls drivers.
    public sealed class Decoder : IDeviceAdapter
    {
        private volatile Profile profile;
        private bool initialized, disposed;

        public int ApiVersion { get { return 1; } }
        public string Id { get { return "Penda.Device"; } }

        public void Initialize(Stream profile)
        {
            if (disposed) throw new ObjectDisposedException("Decoder");
            if (initialized) throw new InvalidOperationException("需要重新创建设备适配实例。");
            initialized = true;
            if (profile != null)
            {
                this.profile = new Profile(profile);
                return;
            }
            using (Stream example = typeof(Decoder).Assembly.GetManifestResourceStream("Penda.Device.Example"))
            {
                if (example == null) throw new InvalidDataException("缺少内置设备配置。");
                this.profile = new Profile(example);
            }
        }

        private static bool Matches(Profile p, DeviceInfo device)
        {
            return p != null && device.Vendor == p.Device.Vendor && device.Product == p.Device.Product &&
                   device.Page == 13 && (device.Usage == 1 || device.Usage == 2) &&
                   device.Usage == p.Device.Usage && device.Length == p.Device.Length;
        }

        public bool Supports(DeviceInfo device)
        {
            return Matches(profile, device);
        }

        public bool TryDecode(DeviceInfo device, byte[] report, out DecodedPen pen)
        {
            pen = default(DecodedPen);
            Profile p = profile;
            if (!Matches(p, device) || report == null || report.Length != device.Length ||
                report[0] != p.ReportId) return false;

            int flags = report[p.FlagsOffset];
            if ((flags & ~p.AllowedMask) != 0) return false;
            DecodedPen sample = new DecodedPen();
            if (!p.X.Read(report, out sample.X) || !p.Y.Read(report, out sample.Y) ||
                !p.Pressure.Read(report, out sample.Pressure)) return false;
            if ((flags & p.ContactMask) == 0) sample.Pressure = 0;

            sample.Extras.Available = p.Features;
            if ((flags & p.Button1Mask) != 0) sample.Extras.Buttons |= 1;
            if ((flags & p.Button2Mask) != 0) sample.Extras.Buttons |= 2;
            sample.Extras.Eraser = (flags & p.EraserMask) != 0;
            if (p.TiltXOffset >= 0)
            {
                int x = unchecked((sbyte)report[p.TiltXOffset]);
                int y = unchecked((sbyte)report[p.TiltYOffset]);
                if (x < -90 || x > 90 || y < -90 || y > 90) return false;
                sample.Extras.TiltX = x;
                sample.Extras.TiltY = y;
            }
            if (p.RotationOffset >= 0)
            {
                int i = p.RotationOffset;
                int rotation = report[i] | (report[i + 1] << 8);
                if (rotation > 359) return false;
                sample.Extras.Rotation = rotation;
            }
            pen = sample;
            return true;
        }

        public void Dispose()
        {
            disposed = true;
            profile = null;
        }
    }
}
