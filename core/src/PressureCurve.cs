// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;
using Penda.Contracts;

namespace Penda.Core {
    internal static class PressureCurve {
        internal static double Map(Parameters settings, double p) {
            int StartX = settings.StartX, X = settings.X, Y = settings.Y;
#if LIGHT
            // Blend back into the unmodified curve before its control point.
            p = BoostLight(p, StartX / 100.0, Math.Min(.25, X / 100.0));
#endif
            if(p<=StartX/100.0)return 0;
            if(p>=1)return 1;
            if(X==Y&&StartX==0)return p;
            if(p==X/100.0)return Y/100.0;
            double a=Y*(100-X)*(p-StartX/100.0);
            double b=(100-Y)*(X-StartX)*(1-p);
            return a/(a+b);
        }

#if LIGHT
        static double BoostLight(double p, double start, double end) {
            if (p <= start || p >= end) return p;
            double remaining = (end - p) / (end - start);
            return p + 2.0 * (p - start) * remaining * remaining;
        }
#endif
    }
}
