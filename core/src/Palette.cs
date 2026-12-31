// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
using System;

namespace Penda {
    // A slot selects an entry in Order. Id remains stable across releases.
    sealed class Preset {
        public readonly int Id;
        public readonly string Name,Material,Clip;
        Preset(int id,string name,string material,string clip){
            Id=id;Name=name;Material=material;Clip=clip;
        }
        public static readonly Preset[] Order={
            new Preset(0,"奶油","奶油般顺滑，带一点黏感","Glide"),
            new Preset(1,"水润","薄水膜下带一点奶油的绵密感","Dew"),
            new Preset(2,"板面","数位笔划过光滑硬板","Tablet"),
            new Preset(5,"细纹","软铅笔描线","Graphite"),
            new Preset(4,"纸笺","钢笔写在信纸上","Letter"),
            new Preset(6,"炭砂","炭条擦过粗纹纸","Charcoal"),
            new Preset(3,"砂糖","糖壳细细碎开，软糖黏着笔尖抹开","Sugar")
        };
        public static int Slot(int id){return Array.FindIndex(Order,p=>p.Id==id);}
    }
}
