// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;


namespace Penda {
    // Normalize a filtered global stroke to the same scale as an HID pen.
    static class DragInput {
        public static void Feed(Stroke stroke,double now,int x,int y,int width){
            double scale=Math.Max(800,width);
            stroke.Feed(new IntPtr(-1),x/scale,y/(scale*.63),.42,now);
        }
    }

}

