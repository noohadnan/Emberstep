using UnityEngine;

namespace Emberstep
{
    /// <summary>Connected fluid surfaces for the hand cast and a forward-breaking wave with a curling lip.</summary>
    internal sealed partial class ElementEffects
    {
        readonly Vector3[] _stream = new Vector3[49];
        readonly Vector3[] _ring = new Vector3[9];
        readonly Vector3[] _section = new Vector3[27];

        // Attach longitudinal flow coordinates to a strip between two adjacent cross sections.
        void Surface(bool first, Vector3 a, Vector3 b, float u, float v, float next, int mode, float alpha)
        {
            Pair(first,(a+b)*.5f,(b-a)*.5f,u,mode,0,Color.white,alpha);
            _uv[_uv.Count-2]=new Vector4(u,v,mode,0);
            _uv[_uv.Count-1]=new Vector4(u,next,mode,0);
        }

        void Spray(Vector3 p, Vector3 velocity, float size, float strength)
        {
            Vector3 across = Vector3.Cross(_view,velocity).normalized * size;
            Pair(true,p-velocity,across*.08f,0,8,0,Color.white,strength);
            Pair(false,p,across,.61f,8,0,Color.white,strength);
            Pair(false,p+velocity*.48f,across*.14f,1,8,0,Color.white,strength);
        }

        // Parallel transport prevents the cross-section flipping on a vertical turn.
        void Stream(float radius, float fade)
        {
            Vector3 normal = _view;
            for(int j=0;j<=48;j++)
            {
                float u=j/48f;
                Vector3 axis=(_stream[Mathf.Min(48,j+1)]-_stream[Mathf.Max(0,j-1)]).normalized;
                normal = Vector3.ProjectOnPlane(normal,axis).normalized;
                if (normal.sqrMagnitude < .5f) normal = Vector3.Cross(axis,Up).normalized;
                Vector3 side = Vector3.Cross(axis,normal);
                float r=radius*(.76f + .18f*Mathf.Cos(u*16-Time.time*13)+.1f*Mathf.Sin(u*42-Time.time*8));
                r*=Ease(u*8)*Ease((1-u)*13);
                for(int k=0;k<=8;k++)
                {
                    float a=k*.785398f;
                    Vector3 p=_stream[j]+(normal*Mathf.Cos(a)+side*Mathf.Sin(a))*r;
                    if(j>0) Surface(k==0,_ring[k],p,k/8f,(j-1)/48f,u,7,fade);
                    _ring[k]=p;
                }
            }
        }

        void Whip(float age, float fade)
        {
            Vector3 f=_hero.CastForward, side=Vector3.Cross(Up,f);
            Vector3 from=_hero.Pose != null ? _hero.Pose.Palm : _hero.Chest;
            Vector3 tip=_hero.CastOrigin + f*_hero.CastTravel + Up;
            float load=Ease(age/.21f);
            for(int j=0;j<=48;j++)
            {
                float u=j/48f, bend=Mathf.Sin(u*Mathf.PI);
                float turn=u*5.1f-age*7.3f;
                _stream[j]=Vector3.Lerp(from,tip,u)+bend*load*
                    (Up*(.48f+.74f*Mathf.Cos(turn))+side*(1.41f*Mathf.Sin(turn)-.47f));
            }
            Stream(.295f*load*fade,fade);
            for(int j=0;j<68;j++)
            {
                float t=Mathf.Repeat(age*1.7f+Hash(j),1);
                int k=Mathf.Clamp((int)(t*48),1,47);
                Vector3 dir=(_stream[k+1]-_stream[k-1]).normalized;
                Vector3 p=_stream[k]+(side*(Hash(77+j)-.5f)+Up*(Hash(j+14)-.5f))*(.44f+t*.83f);
                Spray(p,dir*(.057f+.14f*Hash(j)) - Up*t*.056f, .013f+Hash(29+j)*.035f, fade*load);
            }
            Illuminate(tip,Foam,1.15f*fade,3f);
        }

        void Binding()
        {
            float age=_hero.BindAge, fade=Ease(_hero.BindLeft/.22f);
            float ice=_hero.Frozen?Ease(age/.23f):0f;
            Vector3 foot=_hero.Snared.position;
            if(ice<1)
            {
                // Carry the end of the lash round the hips, then let the water drain into the ice.
                for(int j=0;j<=48;j++)
                {
                    float u=j/48f;
                    float a=u*8.7f+age*5.9f;
                    Vector3 p=foot+Radial(a)*(.59f+.08f*Mathf.Sin(2*a))+Up*(.34f+u*1.12f+.18f*Mathf.Sin(a));
                    if (!_hero.Frozen && u<.45f && _hero.Pose!=null)
                        p=Vector3.Lerp(_hero.Pose.Palm,p,Ease(u/.45f+age*3.8f));
                    _stream[j]=p;
                }
                Stream(.27f*fade*(1-ice),fade);
            }
            for(int i=0;i<26;i++)
            {
                float t=Mathf.Repeat(age*1.85f+Hash(i),1f);
                Vector3 p=foot+Radial(i*2.4f+age*3.4f)*(.61f+t*.38f)+Up*((1-t*t)*1.13f);
                Spray(p,Vector3.down*.087f,.036f,fade*(1-ice));
            }
            if (_hero.Frozen)
                for(int i=0;i<10;i++)
                {
                    Vector3 dir=Radial(i*.6283f);
                    Crystal(foot+dir*.39f,(dir*.33f+Up*(.8f+Hash(i)*1.25f))*ice*fade,.22f*ice*fade,i);
                }
            Illuminate(foot+Up,Foam,(2f+2f*ice)*fade,3f);
        }

        void TidalBreak()
        {
            Vector3 f=transform.forward, right=transform.right, center=_hero.WaveFront;
            float age=_hero.RitualAge, t=_hero.ImpactAge, plunge=Mathf.Sqrt(_hero.Drop);
            float fade=1-Ease((t-.16f)/.65f), span=_hero.WaveSpan;
            float height=Ease(age/.25f)*(.72f+4.32f*_hero.Lift);
            // Vertical profile: leading wash, steep concave face, curling overhang, trailing swell.
            for(int i=0;i<=80;i++)
            {
                float x=i/40f-1;
                float edge=1f-Ease((Mathf.Abs(x)-.62f)/.38f);
                float h=height*(.025f+.975f*edge)*(.96f+.062f*Mathf.Sin(x*13+age*5)+.045f*Mathf.Cos(x*27-age*3));
                float churn=.16f*Mathf.Cos(26*x+age*4f)+.13f*Mathf.Sin(13*x-age*3f);
                Vector3 basePoint=center+right*(x*span)-f*(x*x*1.32f-churn);
                for(int j=0;j<=26;j++)
                {
                    float v=j/26f;
                    float y, z;
                    if(j<=10)
                    {
                        float a=j*.1f;
                        y=.77f*a*a;
                        z=Mathf.Lerp(1.6f,-1.45f,Mathf.Sin(a*1.57f))+.52f*a*a;
                    }
                    else if(j<=18)
                    {
                        float a=(j-10)*.125f;
                        y=.77f+.23f*Mathf.Sin(a*2.54f);
                        z=-.93f+2.32f*a;
                    }
                    else
                    {
                        float a=(j-18)*.125f;
                        y=.90f*(1-Ease(a))+.12f*Mathf.Sin(a*3.14f);
                        z=1.39f-6.83f*a;
                    }
                    float crest=Ease((v-.33f)/.33f);
                    y*=1f-plunge*(.84f+.16f*crest);
                    z+=plunge*crest*1.65f;
                    z*=.42f+edge*.58f;
                    z+=plunge*(1-v)*(1.52f+2.43f*churn);
                    Vector3 p=basePoint+Up*(.045f+h*y*fade)+f*z*Ease(age/.48f);
                    if(i>0) Surface(j==0,_section[j],p,v,(i-1)/80f,i/80f,9,fade*Ease(age/.18f));
                    _section[j]=p;
                }
                if (i%2!=0) continue;
                for(int k=0;k<6;k++)
                {
                    int seed=i*37+k;
                    float u=Mathf.Repeat(age*1.73f+Hash(seed),1);
                    Vector3 spray=_section[16]+f*(u*1.5f)+right*(Hash(seed+89)-.5f)*.42f;
                    spray+=Up*(u*(2.4f+Hash(seed+47)*2.6f)-u*u*4.3f)*fade;
                    Spray(spray,f*.136f+Up*(.14f-.32f*u),.028f+.05f*Hash(seed+3),fade*(1-u)*edge*Ease(age/.4f));
                }
            }
            if(t>-.12f)
            {
                // An irregular wall of spray lifts in the direction of travel as the lip folds under.
                for(int k=0;k<7;k++)
                for(int j=0;j<=72;j++)
                {
                    float x=j/36f-1;
                    float phase=Ease((t+.12f-k*.025f)/.48f);
                    float spray=(1-x*x)*Mathf.Sin(phase*Mathf.PI);
                    float plume=(.61f+.34f*Mathf.Sin(x*17+k*2f)+.23f*Mathf.Cos(x*32+age*11))*spray;
                    Vector3 p=center+right*x*(span+phase*.83f)+f*(3*phase+.49f*k-2.4f-x*x);
                    Pair(j==0,p+Up*plume*.96f,(Up+f*.62f)*plume,x*8,1,k,Color.white,fade*.74f);
                }
                for(int i=0;i<200;i++)
                {
                    float u=Mathf.Clamp01((t+.12f-Hash(i)*.12f)/.81f);
                    Vector3 dir=f*Hash(i+32)+right*(Hash(i+73)-.5f);
                    Vector3 p=center+right*(Hash(i+156)-.5f)*span*2+dir*u*3.5f;
                    p+=Up*(.15f+Mathf.Sin(u*Mathf.PI)*(.52f+Hash(i)*2.5f));
                    Spray(p,dir*.14f+Up*(.29f-u*.58f),.09f,fade);
                }
                for(int i=0;i<21;i++)
                {
                    float w=Ease((t-Hash(i)*.16f)/.16f)*fade;
                    Crystal(center+right*((i-10)*.47f)+f*Hash(i),(f*1.23f+Up*(.86f+Hash(-i)*2.14f))*w,.36f*w,i);
                }
            }
            Illuminate(center+Up,Foam,4f*fade,6f);
        }
    }
}
