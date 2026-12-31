// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
namespace Penda.Contracts {
    // Device plugins are selected separately from the audio engine.
    public interface IDeviceAdapter : IReportDecoder,IDisposable {
        int ApiVersion {get;}
        string Id {get;}
        void Initialize(Stream profile);
    }
}
