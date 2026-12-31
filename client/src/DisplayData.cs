// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System.IO;
namespace Penda {
    static class DisplayData {
        internal static Stream Open(string name){
            return typeof(DisplayData).Assembly.GetManifestResourceStream(name);
        }
    }
}
