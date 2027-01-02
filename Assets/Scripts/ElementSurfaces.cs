using UnityEngine;

namespace Emberstep
{
    /// <summary>Curved fluid sheets, ice prisms and fault blocks built directly into the element mesh.</summary>
    internal sealed partial class ElementEffects
    {
        static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        static float Ease(float t) => Mathf.SmoothStep(0, 1, t);
        static readonly Color Shale = new Color(.25f, .21f, .17f);
        static readonly Color Basalt = new Color(.105f, .105f, .124f);

        readonly System.Collections.Generic.List<(Vector3 at, Vector3 normal, float time)> _breaks = new();
        internal void ClearDebris() => _breaks.Clear();
        internal void BreakSurface(Vector3 at, Vector3 direction)
        {
            if (_breaks.Count >= 12) _breaks.RemoveAt(0);
            _breaks.Add((at, -direction, Time.time));
            FeelAndVfxManager.Instance?.PlayLandPuff(at);
        }

        void ScatterDebris()
        {
            for (int k=_breaks.Count-1;k>=0;k--)
            {
                var hit = _breaks[k];
                float t = Time.time-hit.time;
                if (t>1.28f) { _breaks.RemoveAt(k); continue; }
                float fade = 1f-Ease((t-.76f)/.52f);
                for(int j=0;j<20;j++)
                {
                    int seed=j+31*k;
                    Vector3 toss = hit.normal*(1.2f+Hash(seed)*2.35f) + Radial(seed*2.4f)*1.45f;
                    Vector3 p=hit.at+toss*Mathf.Min(t,.61f);
                    p.y=Mathf.Max(.074f, p.y+t*(1.6f+Hash(seed+12)*4.55f-11f*t));
                    float size=(.07f+Hash(seed+40)*.14f)*fade;
                    Slab(p,new Vector3(size*1.65f,size*.53f,size),
                        Quaternion.Euler(seed*63f,t*270f,seed*17f+t*333f),seed,j%3==0?Basalt:Shale);
                }
                for(int j=0;j<6;j++)
                {
                    Vector3 at=hit.at+hit.normal*.34f+Radial(j*2.4f)*(.15f+t);
                    for(int n=0;n<=7;n++)
                    {
                        float u=n/7f;
                        Pair(n==0,at+Up*(u*1.6f+t-.83f),Vector3.Cross(Up,_view)*(.42f+.64f*t),
                            u,6,j,Shale,fade*(1-u)*.85f);
                    }
                }
            }
        }

        void Pyre(float age, float fade)
        {
            Vector3 f = _hero.CastForward, right = Vector3.Cross(Up, f);
            float burst = age - _hero.ConvergeTime;
            float length = Vector3.Distance(_hero.CastOrigin, _hero.Convergence);
            Vector3 hearth = _hero.Convergence + Up * .82f;
            for (int k = 0; k < 4 && burst < .26f; k++)
            for (int j = 0; j <= 44; j++)
            {
                float u = j / 44f;
                float d = _hero.CastTravel * u;
                float phase = d * 1.37f - age * 11f + k * Mathf.PI;
                Vector3 radial = Mathf.Cos(phase) * right + Mathf.Sin(phase) * Up * .71f;
                float bell = Mathf.Sin(Mathf.PI * d / Mathf.Max(.01f,length));
                Vector3 p = _hero.CastOrigin + Up * 1.09f + f * d + radial * (.19f + .96f * bell);
                if (_hero.Pose != null && !_hero.Weapon.Dual)
                    p = Vector3.Lerp(_hero.Pose.Palm, p, Ease(u * 4f + age - .18f));
                float w = (.24f + .47f * u) * Ease(age / .21f) * (1f - Ease(burst / .26f));
                Pair(j==0, p, (k < 2 ? Up : right) * w, d * 1.9f, 2, k, Color.white, .86f);
            }
            if (burst > 0f)
            {
                float radius = Ease(burst / .29f) * 3.15f;
                for (int k=0;k<19;k++)
                for (int j=0;j<=18;j++)
                {
                    float t = j / 18f;
                    Vector3 radial = Radial(k * 2.4f + t * 1.56f + burst * 4.7f);
                    Vector3 p = hearth + radial * radius * (.14f + .86f * Mathf.Sin(t * 2.46f));
                    p += Up * (t * (1.55f + Hash(k) * 2.3f) * fade - .63f);
                    Pair(j==0,p,Vector3.Cross(Up,radial) * ((1f-t) * 1.23f), t*6,2,k,Color.white,fade*(1f-t*t));
                }
                for(int i=0;i<64;i++)
                {
                    Vector3 dir = Radial(i*2.4f) * (2+Hash(i)*4) + Up * (2+Hash(-i)*6);
                    Vector3 p = hearth + dir * burst - Up * (5*burst*burst);
                    Streak(p,p+dir*.062f,.048f,Gold,fade);
                }
            }
            Illuminate(_hero.CastOrigin + f * _hero.CastTravel + Up, Gold, (burst > 0 ? 6f : 2f)*fade,6);
        }

        void Furnace(SunfallFire fire)
        {
            // The two coils return at the edge of the empowered burn. Leave the middle clear for melee.
            float age = fire.Age;
            float strength = Ease(age / .3f) * fire.Heat;
            for (int k = 0; k < 2; k++)
            for (int j = 0; j <= 64; j++)
            {
                float u = j / 64f;
                float a = k * Mathf.PI + age * 3.8f - u * 3.12f;
                Vector3 radial = Radial(a);
                float height = (.34f + .67f * fire.Pulse) * (1f - u);
                Vector3 p = fire.Center + radial * (Mathf.Max(0,fire.Reach(radial) - .18f * u)) + Up * height;
                Pair(j==0, p, (Up - radial * .53f) * height, u * 12, 2, k, Color.white, strength);
            }
        }

        void Crystal(Vector3 root,Vector3 length,float r,int seed)
        {
            if (r < .003f) return;
            Vector3 axis=length.normalized;
            Vector3 x=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Up).normalized*r;
            Vector3 y=Vector3.Cross(axis,x);
            for(int i=0;i<5;i++)
            {
                float a=i*1.256637f+seed,b=a+1.256637f;
                Vector3 l=x*Mathf.Cos(a)+y*Mathf.Sin(a), m=x*Mathf.Cos(b)+y*Mathf.Sin(b);
                Vector3 edge=(l-m)*.5f,mid=(l+m)*.5f;
                Pair(true,root,Vector3.zero,0,4,seed,Color.white,1);
                Pair(false,root+length*.21f+mid,edge,.21f,4,seed,Color.white,1);
                Pair(false,root+length*.69f+mid*.72f,edge*.72f,.69f,4,seed,Color.white,1);
                Pair(false,root+length,Vector3.zero,1,4,seed,Color.white,1);
            }
            Streak(root+length*.82f,root+length*1.12f,r*.36f,Foam,.84f);
        }

        // Irregular, flat-topped chips can tumble as a whole on their way into the core.
        void Slab(Vector3 center, Vector3 size, Quaternion turn, int seed, Color tint)
        {
            Vector3 tall = turn * Up * size.y;
            for(int i=0;i<6;i++)
            {
                Vector3 a = turn * Vector3.Scale(Radial(i*1.0472f),size) * (.8f+.28f*Hash(seed+i));
                Vector3 b = turn * Vector3.Scale(Radial((i+1)*1.0472f),size) * (.8f+.28f*Hash(seed+(i+1)%6));
                Vector3 edge=(a-b)*.5f, mid=(a+b)*.5f;
                Pair(true,center-tall,Vector3.zero,0,5,seed,tint*.54f,1);
                Pair(false,center-tall*.46f+mid,edge,.32f,5,seed,tint*.88f,1);
                Pair(false,center+tall+mid*.89f,edge*.89f,.94f,5,seed,tint,1);
                Pair(false,center+tall,Vector3.zero,1,5,seed,tint*1.5f,1);
            }
        }

        // Two shells grow around the captive. Each plate has its own broken rim, depth and inward face.
        void Geode(Vector3 core, float age, float t, float fall)
        {
            float gather=Ease((age-.54f)/.83f);
            float crush=_hero.Crush;
            float radius=2.04f*gather*(1-Ease(t/.16f))*(1f-.22f*crush);
            if(radius<.02f) return;
            float split=(1.29f+.39f*Ease((age-.9f)/.44f))*(1f-crush);
            float depth=1f-.41f*crush+.13f*fall;
            Quaternion tilt=Quaternion.AngleAxis(-12f,transform.forward);
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 pole=tilt*Up*side;
                Vector3 half=core+pole*split;
                float azimuth=(age*.57f+.47f*crush)*side;
                // The rims meet first. Broken stone teeth interlock along the seam.
                for(int i=0;i<14;i++)
                {
                    float a=(i+(side>0?.5f:0f))*Mathf.PI/7f+azimuth;
                    Vector3 d=tilt*Radial(a);
                    float h=radius*(.12f+.096f*Hash(i+31*side));
                    Vector3 at=half+d*(radius*.85f)+pole*h*(.1f+.45f*crush);
                    Slab(at,new Vector3(.24f*radius,h,.28f*radius),tilt*Quaternion.LookRotation(Radial(a)),i,Shale);
                }
                pole*=depth;
                for(int row=0;row<5;row++)
                {
                    int columns=17-row*3;
                    for(int j=0;j<columns;j++)
                    {
                        int seed=row*53+j+side*198;
                        float rad=radius*(.89f+Hash(seed)*.229f);
                        float a=azimuth+row*.71f+j*6.283185f/columns;
                        float b=a+6.283185f/columns;
                        float lo=row*.314159f,hi=lo+.314159f;
                        // Let neighbouring columns share their fault line without forming a regular grid.
                        float slant=(Hash(seed)-.5f)*.21f;
                        float next=(Hash(seed-j+(j+1)%columns)-.5f)*.21f;
                        Vector3 l=tilt*Radial(a-slant)*Mathf.Cos(lo)+pole*(Mathf.Sin(lo)+slant*.65f);
                        Vector3 r=tilt*Radial(b-next)*Mathf.Cos(lo)+pole*(Mathf.Sin(lo)+next*.65f);
                        Vector3 u=tilt*Radial(a+slant)*Mathf.Cos(hi)+pole*(Mathf.Sin(hi)-slant*.65f);
                        Vector3 v=tilt*Radial(b+next)*Mathf.Cos(hi)+pole*(Mathf.Sin(hi)-next*.65f);
                        Vector3 bottom=half+(l+r)*(.5f*rad), top=half+(u+v)*(.5f*rad);
                        Vector3 edge=(l-r)*(.483f*rad), rim=(u-v)*(.483f*rad);
                        Color stone=Color.Lerp(Basalt,Shale,Hash(seed+43))*.88f;
                        Pair(true,half+(bottom-half)*.75f,edge*.75f,0,11,seed,stone*.5f,1);
                        Pair(false,bottom,edge,.09f,11,seed,stone,1);
                        Pair(false,top,rim,.92f,11,seed,stone,1);
                        Pair(false,half+(top-half)*.75f,rim*.75f,1,11,seed,stone,1);
                        if(row!=0) continue;
                        Pair(true,bottom,edge,0,11,seed,stone,1);
                        Pair(false,half,Vector3.zero,1,11,seed,stone,1);
                        Streak(bottom+edge,bottom-edge,.109f,Gold,1.06f);
                    }
                }
                // Long, tapering trails trace the orbit of splinters above and below the fault.
                for(int j=0;j<6;j++)
                for(int i=0;i<=28;i++)
                {
                    float u=i/28f;
                    Vector3 d=tilt*Radial(azimuth*4+j*1.0472f-side*u*.89f);
                    Vector3 p=core+d*(radius*(1.23f+j*.087f))+pole*(split*.43f+u*.43f);
                    Pair(i==0,p,pole*(.068f*radius*(1-u)),u,0,0,Gold,gather*(1-u)*.74f);
                }
            }
            float shock=Ease((crush-.57f)/.43f)*(1-Ease(fall*3f));
            if (shock>0f)
            {
                for (int j=0;j<40;j++)
                {
                    Vector3 d=tilt*Radial(j*2.4f);
                    float r=radius*(1.08f+(.4f+Hash(j))*shock);
                    Vector3 at=core+d*r+Up*(Hash(j+18)-.5f)*shock;
                    Streak(at-d*.66f,at,.09f,Gold,shock);
                    Slab(at,Vector3.one*(.114f*shock),Quaternion.Euler(j,age*300f,j*80),j,Basalt);
                }
            }
            Illuminate(core,Gold,6f*gather+6f*shock,6f);
        }

        void Rift()
        {
            float age=_hero.RitualAge, t=_hero.ImpactAge, fall=_hero.Drop;
            float fade=1f-Ease((t-.46f)/.82f);
            float spread=Ease(age/.56f);
            Vector3 ground=_hero.Epicenter, core=ground+Up*(_hero.Altitude+1f);
            Geode(core,age,t,fall);
            float shadow=(2.2f+3.16f*_hero.Lift)*spread;
            for(int j=0;j<=72;j++)
            {
                Vector3 p=Radial(j*.08726646f)*shadow*.5f;
                Pair(j==0,ground+Up*.026f+p,p,j,10,0,Basalt,fade*.65f);
            }
            float shelf=_hero.ShelfHeight;
            if (shelf>.005f)
                Slab(_hero.Anchor+Up*(shelf-1.45f),new Vector3(1.61f,1.45f,1.57f),Quaternion.identity,32,Shale);
            for(int i=0;i<16;i++)
            {
                Vector3 dir=Radial(i*2.4f), tangent=Vector3.Cross(dir,Up);
                float distance=spread*(3.23f+Hash(i)*2.4f);
                // The fractures trace out before the plates lift, then widen at impact.
                for(int j=0;j<=14;j++)
                {
                    float u=j/14f;
                    Vector3 p=ground+dir*distance*u+tangent*(Hash(i*53+j)-.5f)*.48f+Up*.035f;
                    Pair(j==0,p,tangent*((.054f+.095f*fall)*(1-u)*fade),u,11,i,Basalt*.23f,1);
                }
                float surge=Ease((t-.12f*Hash(i))/.26f);
                Vector3 basePoint=ground+dir*(distance*.75f);
                if ((basePoint-_hero.Anchor).sqrMagnitude<2.3f) continue;
                float tall=(.42f*spread+surge*(.96f+Hash(i)*2.31f))*fade;
                Quaternion angle=Quaternion.LookRotation(dir)*Quaternion.Euler((12f+surge*23f)*fade,0f,10f*fade);
                Slab(basePoint-Up*.46f,new Vector3(1f,tall+.21f,1.26f)*fade,angle,i,Shale);
            }
            // Thin, tilted bands of debris tighten toward the split between the two halves.
            if (t < 0f && age > .25f)
            {
                Quaternion tilt = Quaternion.Euler(21f,0f,-13f);
                for (int i=0;i<74;i++)
                {
                    float angle = i*2.4f + age*(i%2==0 ? 2.81f : -2.16f);
                    float radius = 2.24f + Hash(i)*1.49f;
                    float pull = Ease((age-.25f)/.86f)*(1f-fall)*(1f-.95f*_hero.Crush);
                    Vector3 d = tilt * Radial(angle);
                    Vector3 p = core + d*radius + Up*(Hash(i+38)-.5f)*.43f;
                    float size = (.04f+.14f*Hash(i+74))*pull;
                    Slab(p,new Vector3(size,size*.65f,size*1.55f),Quaternion.Euler(i*7f,-angle*57.296f,34f),i,Shale);
                    for (int j=0;j<=6;j++)
                    {
                        float u=j/6f;
                        Vector3 trail = tilt * Radial(angle - (i%2==0 ? 1 : -1)*u*.57f);
                        Pair(j==0,p+(trail-d)*radius,Up*size*.64f, u,6,i,Shale,pull*(1-u)*.69f);
                    }
                }
            }
            for(int i=0;i<86;i++)
            {
                Vector3 dir=Radial(i*2.39996f);
                float r=.19f+Hash(i+138)*.43f;
                float lag=Hash(i)*.56f;
                float arc=Ease((age-.13f-lag)/(.93f-lag*.48f));
                bool wall = _hero.AbsorbedWall && i < 18;
                if (arc<=0f && !wall) continue;
                float y=2f*(i+.5f)/86f-1f;
                Vector3 shell=dir*Mathf.Sqrt(1f-y*y)+Up*y;
                Vector3 start=ground+dir*(1.2f+4.13f*Hash(i+341))-Up*r;
                if(wall)
                {
                    Vector3 side=Vector3.Cross(Up,_hero.CastForward);
                    start=_hero.WallCenter+side*((i%9-4)*.42f)+Up*(i<9?.57f:-.57f);
                    r=Mathf.Lerp(.51f,r,arc);
                }
                Vector3 p=Vector3.Lerp(start,core,arc);
                // Pull a broken shell together, leaving a gap across the equator.
                float orbit=age*1.54f+arc*2.1f;
                p+=Quaternion.AngleAxis(orbit*57.296f,Up)*shell*(arc*(1.49f+.48f*Hash(i)));
                p+=Vector3.Cross(dir,Up)*(Mathf.Sin(arc*Mathf.PI)*1.65f);
                p+=Up*(Mathf.Sign(y)*arc*1.45f*(1f-_hero.Crush));
                p=Vector3.Lerp(p,core+Vector3.Scale(p-core,new Vector3(.78f,.61f,.78f)),_hero.Crush);
                if (t<0f) r*=1f-.48f*Ease((age-.68f)/.63f);
                if (t>=0f)
                {
                    Vector3 debris=ground+dir*(.65f+Ease(t/.72f)*(1.25f+Hash(i+32)*4.42f));
                    debris+=Up*(Mathf.Max(-r, .68f+t*(Hash(i)*8f-10f*t))-.45f*(1f-fade));
                    p=Vector3.Lerp(p,debris,Ease(t/.11f));
                    r*=Mathf.Lerp(.52f,.79f,Ease(t/.13f))*fade;
                }
                float spin=(age+Mathf.Max(0,t)*2f)*(68f+Hash(i)*120f);
                Slab(p,new Vector3(r,r*.79f,r*1.21f),Quaternion.Euler(spin,i*91f,spin*.7f),i,i%3==0?Basalt:Shale);
            }
            if(t>=0f)
            {
                float front=Ease(t/.58f);
                Ring(ground+Up*.12f,front*8.4f,.53f*(1-front),Gold,1-front);
                for(int i=0;i<84;i++)
                {
                    Vector3 d=Radial(i*2.4f);
                    Vector3 velocity=d*(2.1f+Hash(i)*8.48f)+Up*(2.73f+Hash(89+i)*9.3f);
                    Vector3 p=ground+d*1.17f+Up*.41f+velocity*t-Up*(11.86f*t*t);
                    if(p.y<ground.y) continue;
                    float r=.047f+Hash(48+i)*.105f;
                    Slab(p,new Vector3(r,r*1.38f,r),Quaternion.Euler(i,t*423,i*32f),i,Basalt);
                    Streak(p-(velocity-Up*23.72f*t)*.081f,p,.049f,Gold,1-front);
                }
                Illuminate(ground+Up*1.43f,Gold,9.2f*(1-front),8.3f);
            }
            // Dust rolls along the ground outside the stone crown.
            if (t>=0f)
                for(int i=0;i<32;i++)
                {
                    Vector3 d=Radial(i*2.4f);
                    Vector3 at=ground+d*(.81f+Ease(t/.8f)*(3.25f+Hash(i)*2.48f));
                    float h=(.63f+Hash(i)*1.36f)*fade;
                    for(int j=0;j<=9;j++)
                    {
                        float u=j/9f;
                        Pair(j==0,at+Up*h*u-d*u*u*.47f,Vector3.Cross(d,Up)*1.25f,u,6,i,Shale,fade*(1f-u)*.75f);
                    }
                }
        }
    }
}
