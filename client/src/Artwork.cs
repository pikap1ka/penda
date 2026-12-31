// Copyright 2026-2027 pika. SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Penda {
    sealed partial class MainWindow {
        void LoadArtwork(){
            var r=root.Resources;
            r["LogoInk"]=LogoInk;
            r["Hood"]=Hood;
            r["Nib"]=Nib;
            r["Tablet"]=TabletInk;
            r["Face"]=PandaFace;
            r["MinimizeGlyph"]=PencilIcons.Minimize;
            r["CloseGlyph"]=PencilIcons.Close;
            r["SettingsGlyph"]=PencilIcons.Settings;
            r["ReconnectGlyph"]=PencilIcons.Reconnect;
            r["ExpandGlyph"]=PencilIcons.Expand;
            r["CheckGlyph"]=PencilIcons.Check;
            for(int i=0;i<7;i++){
                r["Notch"+i]=pinkMarks[i%3];
                r["Next"+i]=blueMarks[(i+2)%3];
            }
        }
    }
}
