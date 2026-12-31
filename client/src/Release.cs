// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle(Penda.Release.Title)]
[assembly: AssemblyProduct("Penda Developer Edition")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
[assembly: AssemblyInformationalVersion("1.3.0")]

namespace Penda {
    static class Release {
        public const string Label="Developer Edition", Title="Penda "+Label;
        public const string Settings="settings-v2.txt", Profile="pen-profile-v2.json";
        internal static string DataRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PendaDeveloper");
    }
}
