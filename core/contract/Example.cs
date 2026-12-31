// Copyright 2026 pika. SPDX-License-Identifier: Apache-2.0
using System;
using Penda.Contracts;
public static class Example {
    public static void Run(IPenCore core) {
        using (core) {
            if (core.ApiVersion != Api.Version) throw new NotSupportedException();
            core.Initialize(Api.Offline);
            core.Update(new Parameters(3, .55, 0, 50, 50));
            var pcm = new short[441 * Api.Channels];
            var state = core.Process(new PenFrame(0, .57, .10, true));
            core.Render(pcm);
            Console.WriteLine("{0}: {1}", core.Id, state.Pressure);
            core.Process(new PenFrame(10, 0, 0, true));
            core.Stop();
        }
    }
}
