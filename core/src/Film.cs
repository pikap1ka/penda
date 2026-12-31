// Copyright 2026 pika. GNU General Public License version 3 only (GPL-3.0-only).
// See LICENSE and NOTICE for the license and applicable section 7 terms.
namespace Penda {
    // The cream layer follows the same motion; soften its high end so
    // the water film still carries the stroke.
    sealed class Dew : Material {
        readonly Glide cream=new Glide();
        Low blend;
        Low depth,water,roll,sheen,film,polish,edge;
        Patch coat,flow,track;
        Body veil,gel,lip;
        double grip,load,lag;
        public Dew():base(6113){}
        public override void Begin(bool down,int count){
            base.Begin(down,count);
            cream.Begin(down,count);
        }
        protected override void Land(bool fresh){grip=fresh?0:.25;lag=0;}
        public override double Next(double speed,double pressure,double noise){
            double travel=.15+.67*speed;
            grip+=.0023*(1-grip);
            load+=.00062*(pressure-load);
            lag+=.00055*(speed-lag);
            double pool=coat.Read(random,travel,1150,.00085);
            double smear=flow.Read(random,travel,508,.0018);
            double line=track.Read(random,travel,174,.0034);
            double baseLine=depth.Run(noise,.013);
            double body=water.Run(noise,.072+.028*lag)-baseLine;
            double warm=roll.Run(body,.088);
            double surface=sheen.Run(noise,.31)-baseLine-body;
            double filmBand=film.Run(surface,.31);
            double thin=edge.Run(surface-filmBand,.48);
            double smooth=gel.Run(body,.084+.038*lag+.027*pool,.73);
            double fluid=veil.Run(filmBand,.16+.10*smear+.057*lag,.54);
            double gloss=lip.Run(thin,.32+.17*line+.07*smear,.40);
            double thickness=.64+.44*pool+.31*load;
            double movement=.59+.44*smear+.37*(speed-lag);
            double trail=(.32+.23*line)*fluid+(.105+.21*line)*gloss;
            double waterFilm=1.44*grip*(thickness*(.48*warm+.38*smooth)+movement*polish.Run(trail,.43));
            double silky=blend.Run(cream.Next(speed,pressure,noise),.47);
            return .86*waterFilm+(.32+.11*load)*silky;
        }
    }
}
