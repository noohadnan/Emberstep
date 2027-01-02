using System;
using static System.Math;
using static Emberstep.ElementAudio;

namespace Emberstep
{
    /// <summary>Layer filtered impacts and delayed reflections to build rock and lightning sounds.</summary>
    internal sealed class StoneStorm
    {
        readonly Random _random;
        readonly float[] _samples;
        readonly int _rate;
        float Random01() => (float)_random.NextDouble();

        StoneStorm(int rate, float length, int seed)
        {
            _random = new Random(seed);
            _samples = new float[(int)(rate*length)*2];
            _rate = rate;
        }

        // A damped resonator driven by a short burst of pressure. Low frequencies stay centred.
        void Band(float at, float attack, float decay, float hz, float q, float gain, float pan=0f)
        {
            float angle = 6.2831853f*hz/_rate;
            float alpha = (float)Sin(angle)/(2*q);
            float a = 2*(float)Cos(angle)/(1+alpha), b = (alpha-1)/(1+alpha);
            float drive = gain*(float)Sqrt(alpha)/(1+alpha);
            float env=1, onset=1, rate=(float)Exp(-1/(_rate*decay)), ramp=(float)Exp(-1/Max(1,_rate*attack));
            float n1=0,n2=0,p1=0,p2=0;
            int start=(int)(at*_rate)*2;
            int end=Min(_samples.Length,start+2*(int)(_rate*decay*6));
            for(int i=start;i<end;i+=2)
            {
                float n=2*Random01()-1;
                float y=drive*(n-n2)+a*p1+b*p2;
                n2=n1; n1=n; p2=p1; p1=y;
                float s=y*env*(1-onset);
                _samples[i]+=s*(1-pan);
                _samples[i+1]+=s*(1+pan);
                env*=rate;
                onset*=ramp;
            }
        }

        void Fracture(float at,float size,float weight,float pan)
        {
            // A brittle shear precedes the much slower body resonance and grinding tail.
            Band(at,.00024f,.009f*size,2460/size,.64f,weight*.62f,pan);
            Band(at+.003f,.0005f,.026f*size,487/size,1.6f,weight*.74f,pan);
            Band(at+.009f,.001f,.065f*size,162/size,2.4f,weight,pan*.43f);
            Band(at+.012f,.005f,.117f*size,76/size,1.2f,weight*.9f);
        }

        void Stone(Cue cue)
        {
            bool hit=cue==Cue.Collision, wall=cue==Cue.Wall;
            if (cue==Cue.Fall)
            {
                // Reverse a low pressure wave for the instant the suspended mass accelerates.
                Band(.023f,.008f,.075f,96,.82f,1.3f);
                Band(.045f,.02f,.095f,494,.94f,.52f);
                Band(.055f,.03f,.082f,2200,.73f,.16f);
                for(int i=0,j=_samples.Length-2;i<j;i+=2,j-=2)
                {
                    (_samples[i],_samples[j])=(_samples[j],_samples[i]);
                    (_samples[i+1],_samples[j+1])=(_samples[j+1],_samples[i+1]);
                }
                return;
            }
            Fracture(0,hit?1.45f:.89f,hit?1.45f:.97f,0);
            if(hit)
            {
                Band(0,.001f,.26f,49,3.2f,1.6f);
                Band(.032f,.006f,.46f,89,.79f,.85f);
                Band(.076f,.022f,.72f,44,1.6f,.67f);
                Fracture(.087f,1.9f,.95f,-.23f);
                Fracture(.199f,1.46f,.72f,.36f);
                Fracture(.387f,1.21f,.39f,-.6f);
            }
            else
            {
                float stretch=wall?.47f:1.19f;
                for(int k=0;k<11;k++)
                {
                    float u=k/11f;
                    float start=.035f+stretch*(u*u+.107f*Random01());
                    float power=.16f+.43f*Random01();
                    Fracture(start,.61f+Random01()*1.16f,power*.49f,.62f*(Random01()-.5f));
                    Band(start,.026f,.154f,46+u*41,2.3f,power*1.15f);
                    Band(start,.015f,.107f,124+u*39,1.9f,power*.70f);
                    Band(start,.018f,.067f,375+u*120,4.3f,.21f,Random01()-.5f);
                }
            }
            // Falling chunks bounce at decreasing intervals. Small rubble loses energy first.
            int chunks=hit?128:wall?62:127;
            for(int k=0;k<chunks;k++)
            {
                float size=.12f+Random01()*.49f, pan=1.64f*(Random01()-.5f);
                float at=Random01()*(hit?1.68f:wall?.64f:1.19f);
                float strength=(.12f+.43f*Random01())*(hit?1f/(1+at*1.31f):.74f);
                float bounce=.03f+.12f*Random01();
                for(int j=0;j<3;j++)
                {
                    Band(at,.00016f,.016f*size,810/size,.91f,strength*.86f,pan);
                    Band(at,.00027f,.045f*size,195/size,2.8f,strength,pan);
                    at+=bounce;
                    strength*=.54f;
                    bounce*=.57f;
                }
            }
        }

        void Storm(Cue cue)
        {
            bool charge=cue==Cue.Charge, pulse=cue==Cue.Arc;
            bool final=cue==Cue.Thunder;
            if (charge || pulse)
            {
                // One swell of air into the dash. Keep the middle E beats below the initial clap.
                Band(0,.001f,.17f,88,1.4f,charge?1.32f:.62f);
                Band(.006f,.002f,.108f,195,.91f,.87f);
                Band(.014f,.003f,.079f,646,.86f,.71f,-.34f);
                Band(.019f,.004f,.06f,1250,1.1f,.46f,.35f);
                Band(.027f,.003f,.042f,3110,1.2f,.29f,.45f);
                if (charge)
                {
                    for(int i=0,j=_samples.Length-2;i<j;i+=2,j-=2)
                    {
                        (_samples[i],_samples[j])=(_samples[j],_samples[i]);
                        (_samples[i+1],_samples[j+1])=(_samples[j+1],_samples[i+1]);
                    }
                }
                return;
            }

            // Keep the leading edge short and centred. The much heavier boom arrives behind it.
            Band(0,.00012f,.016f,3350,.86f,.95f);
            Band(.007f,.0002f,.027f,2650,1.2f,.59f,-.64f);
            Band(.032f,.0001f,.026f,1850,.93f,.68f,.61f);
            Band(.036f,.0003f,.069f,548,1.35f,.67f,.32f);
            Band(.001f,.00013f,.041f,1150,.74f,.94f);
            Band(.004f,.00032f,.076f,382,.92f,1.08f);
            Band(.019f,.001f,.12f,155,1.5f,.9f);
            Band(.081f,.002f,.24f,83,1.36f,1.4f);
            Band(.085f,.015f,final?.59f:.27f,48,1.35f,.93f);
            // Separate rolls lose treble with distance. Leave dips between the larger reflections.
            int rolls=final?26:8;
            for(int k=0;k<rolls;k++)
            {
                float u=k/(float)rolls;
                float lag=.097f+u*u*(final?3.26f:.61f)+Random01()*.071f;
                float width=.62f+Random01();
                float roll=(1-u*.67f)*(.23f+Random01()*.35f);
                Band(lag,.01f+u*.07f,.14f+u*.28f,76*width,1.22f,roll);
                Band(lag,.007f+u*.06f,.09f+u*.17f,216*width,1.08f,roll*.44f,Random01()-.5f);
            }
            Reflect(.102f,.89f,.61f,1860,-.53f);
            Reflect(.19f,.76f,.45f,920,.56f);
            Reflect(.418f,.69f,.43f,365,-.22f);
            if (final)
            {
                Reflect(.83f,.83f,.62f,425,.33f);
                Reflect(1.31f,.69f,.38f,226,-.46f);
                Reflect(2.43f,.62f,.24f,148,.21f);
            }
        }

        // Replay the first part of the clap at a lower pitch, low-passed and spread across the valley.
        void Reflect(float delay,float pitch,float gain,float cutoff,float pan)
        {
            int start=(int)(delay*_rate);
            float blend=1f-(float)Exp(-6.2831853f*cutoff/_rate);
            float filtered=0;
            int length=Min(_samples.Length/2-start,(int)(_rate*.91f));
            for (int i=0;i<length;i++)
            {
                float pos=i*pitch;
                int index=(int)pos*2;
                float first=(_samples[index]+_samples[index+1])*.5f;
                float next=(_samples[index+2]+_samples[index+3])*.5f;
                filtered+=blend*(first+(next-first)*(pos-(int)pos)-filtered);
                float level=filtered*gain*Min(1f, (length-i)/(.27f*_rate));
                _samples[2*(i+start)]+=level*(1-pan);
                _samples[2*(i+start)+1]+=level*(1+pan);
            }
        }

        public static float[] Render(Cue cue, int rate)
        {
            float seconds = cue switch
            {
                Cue.Split => 1.64f, Cue.Fall => .42f, Cue.Wall => 1.1f, Cue.Collision => 2.52f,
                Cue.Arc => .56f, Cue.Charge => .19f, Cue.Thunder => 4.46f, _ => 1.35f
            };
            var mix=new StoneStorm(rate,seconds,413+(int)cue);
            if(cue>=Cue.Charge) mix.Storm(cue); else mix.Stone(cue);
            var data=mix._samples;
            for(int i=0;i<data.Length;i++)
            {
                if (cue>=Cue.Charge)
                {
                    float tail=Min(rate*.95f,data.Length*.21f);
                    float envelope=Min(1f,Min(i/18f,(data.Length-i)/tail));
                    data[i]=envelope*.91f*(float)Tanh(.53f*data[i]);
                    continue;
                }
                float reflection=i>rate*.241f ? data[i-6743]*.18f+data[i-4796]*.12f : 0;
                float fade=Min(1f,Min(i/36f,(data.Length-i)/Min(rate*.31f,data.Length*.16f)));
                data[i]=fade*(float)Tanh(.84f*data[i]+reflection);
            }
            return data;
        }
    }
}
