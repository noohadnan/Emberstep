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
            if (!charge && !pulse)
            {
                // Closely spaced return strokes, followed by low rolls arriving from different distances.
                for(int j=0;j<5;j++)
                {
                    float at=j*.009f+(.006f*Random01());
                    float pan=(Random01()-.5f)*1.37f;
                    Band(at,.00012f,.026f,3400,1.36f,.91f,pan);
                    Band(at,.00009f,.036f,1290,.72f,.79f,pan);
                    Band(at,.00044f,.064f,341,1.2f,.71f,pan*.68f);
                }
                Band(.019f,.002f,.19f,112,1.2f,1.43f);
                Band(.096f,.002f,final?.71f:.23f,46,2,1.12f);
                for(int k=0;k<(final?26:8);k++)
                {
                    float u=k/(final?26f:8f);
                    float lag=.066f+u*(final?1.92f:.53f)+Random01()*.034f;
                    float width=.6f+Random01();
                    float roll=(1-u*.82f)*(.46f+Random01()*.42f);
                    Band(lag,.009f+u*.07f,.135f+u*.21f,76*width,.86f,roll);
                    Band(lag,.005f+u*.06f,.099f+u*.16f,241*width,.73f,roll*.49f,Random01()-.5f);
                }
            }
            // Electrical leaders with irregular gaps and a rising, tearing edge.
            int arcs=pulse?29:charge?25:48;
            for(int j=0;j<arcs;j++)
            {
                float u=Random01();
                float start=u*(pulse?.34f:charge?.15f:.24f);
                float pan=(Random01()-.5f)*1.46f;
                float amp=(charge?.18f+u*.84f:1-u*.83f);
                float hz=(charge?1300+u*3760:3300-u*2240)*(.73f+Random01()*.51f);
                Band(start,.00009f,.0049f,hz,4.7f,amp*.86f,pan);
                Band(start+.001f,.00009f,.0027f,hz*1.95f,1.25f,amp*.66f,-pan);
                Band(start,.00013f,.012f,hz*.31f,1.7f,amp*.42f,pan*.57f);
            }
            if(pulse||charge)
            {
                // Clusters of short-lived arcs between each larger electrical snap.
                int count=pulse?7:3;
                for(int k=0;k<count;k++)
                {
                    float start=k*.052f+.008f*Random01();
                    for(int j=0;j<9;j++)
                    {
                        float pitch=560+2270*Random01();
                        float at=start+j*.0031f;
                        Band(at,.00009f,.0044f,pitch,6.2f,.37f,Random01()-.5f);
                        Band(at,.00012f,.0038f,pitch*2.17f,3.5f,.24f);
                    }
                }
                Band(0,.004f,.105f,209,1.8f,.44f);
                Band(.009f,.002f,.12f,83,2.2f,.77f);
            }
        }

        public static float[] Render(Cue cue, int rate)
        {
            float seconds = cue switch
            {
                Cue.Split => 1.64f, Cue.Fall => .42f, Cue.Wall => 1.1f, Cue.Collision => 2.52f,
                Cue.Arc => .45f, Cue.Charge => .19f, Cue.Thunder => 3.12f, _ => 1.06f
            };
            var mix=new StoneStorm(rate,seconds,413+(int)cue);
            if(cue>=Cue.Charge) mix.Storm(cue); else mix.Stone(cue);
            var data=mix._samples;
            for(int i=0;i<data.Length;i++)
            {
                float reflection=i>rate*.241f ? data[i-6743]*.18f+data[i-4796]*.12f : 0;
                float fade=Min(1f,Min(i/36f,(data.Length-i)/Min(rate*.31f,data.Length*.16f)));
                data[i]=fade*(float)Tanh(.84f*data[i]+reflection);
            }
            return data;
        }
    }
}
