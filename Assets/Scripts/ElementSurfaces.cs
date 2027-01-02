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
                Vector3 p = fire.Center + radial * (fire.Radius - .18f * u) + Up * height;
                Pair(j==0, p, (Up - radial * .53f) * height, u * 12, 2, k, Color.white, strength);
            }
        }

        void Whip(float age, float fade)
        {
            Vector3 f = _hero.CastForward, side = Vector3.Cross(Up, f);
            Vector3 from = _hero.Pose != null ? _hero.Pose.Palm : _hero.Chest;
            Vector3 to = _hero.CastOrigin + f * _hero.CastTravel + Up;
            for(int k=0;k<3;k++)
            for(int j=0;j<=48;j++)
            {
                float t = j/48f, wave = Mathf.Sin(t*Mathf.PI);
                float a = t*7f-age*12f + k*2.094f;
                Vector3 curl = side * Mathf.Cos(a) + Up * Mathf.Sin(a);
                Vector3 p = Vector3.Lerp(from,to,t) + curl*(wave*.42f+.08f) + side*(wave*.68f);
                Pair(j==0,p,(Up + curl*.7f)*(.11f+.23f*t),t*6,1,k,Color.white,fade);
            }
            Illuminate(to,Foam,1.45f*fade,3f);
        }

        void Spiral(Vector3 foot,float height,float radius,float phase,float turns,float width,float fade)
        {
            for(int j=0;j<=84;j++)
            {
                float u=j/84f, a=phase+turns*6.283f*u;
                Vector3 radial = Radial(a);
                Vector3 p=foot+Up*(height*u)+radial*(radius*(.84f+.16f*Mathf.Cos(6.28f*u)));
                Pair(j==0,p,(Up+radial*.64f)*width*Mathf.Sin(u*3.14159f),u*16,1,phase*.15f,Color.white,fade);
            }
        }

        void Binding()
        {
            float t = _hero.BindAge, fade = Ease(_hero.BindLeft/.22f);
            float ice = _hero.Frozen ? Ease(t/.23f) : 0f;
            Vector3 foot = _hero.Snared.position;
            Spiral(foot,1.98f,.73f,t*8,2.3f,.29f,fade*(1f-ice*.86f));
            if (_hero.Frozen)
                for(int i=0;i<10;i++)
                {
                    Vector3 dir = Radial(i*.6283f);
                    Crystal(foot + dir*.39f, (dir*.33f + Up*(.8f+Hash(i)*1.25f))*ice*fade, .22f*ice*fade, i);
                }
            Illuminate(foot+Up,Foam,(2f+2f*ice)*fade,3f);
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

        void Bloom()
        {
            float age=_hero.RitualAge, lift=_hero.Lift, ice=_hero.Crown, t=_hero.ImpactAge;
            Vector3 foot=_hero.Epicenter, center=foot+Up*(_hero.Altitude+.98f);
            float fade=1f-Ease((t-.34f)/.47f);
            // Release the petals in midair before the target falls through them.
            if (_hero.Drop > 0 && t < .49f)
            {
                float flight = t + .24f;
                for(int j=0;j<44;j++)
                {
                    Vector3 dir=Radial(j*2.4f);
                    Vector3 p=foot+Up*3.54f+dir*(.62f+flight*(2f+Hash(j)*5f));
                    p+=Up*(Hash(j+42)*2f-1f+flight*(Hash(j)*3f-10f*flight));
                    float size=1f-Ease((t-.14f)/.35f);
                    Crystal(p,(dir*Mathf.Cos(j+flight*9f)+Up*Mathf.Sin(j+flight*9f))*.76f*size,.133f*size,j);
                }
            }
            if(t<0f)
            {
                float shell=1f-Ease(Mathf.Sqrt(_hero.Drop)*3.3f);
                for(int k=0;k<3;k++)
                {
                    float a=age*5.8f+k*2.094f;
                    Spiral(foot,1.7f+_hero.Altitude,2.86f-1.54f*lift,a,1.15f,.61f, Ease(age/.26f)*(1f-.78f*ice));
                    for(int j=0;j<=48;j++)
                    {
                        float u=j/48f, theta=(u-.5f)*Mathf.PI;
                        Vector3 p=center+Radial(a+u*7f)*(1.19f*Mathf.Cos(theta))+Up*(1.37f*Mathf.Sin(theta));
                        Pair(j==0,p,Up*(.45f*Mathf.Cos(theta)),u*8,1,k,Color.white,lift*.84f*shell);
                    }
                }
                for(int i=0;i<16;i++)
                {
                    Vector3 dir=Radial(i*2.4f);
                    Vector3 root=center+dir*.47f-Up*1.22f;
                    Crystal(root,(dir*(.76f+Hash(i)*.75f)+Up*(1.26f+Hash(i+19)*2.05f))*ice,.34f*ice*shell,i);
                }
            }
            else
            {
                float spread=Ease(t/.36f);
                Ring(foot+Up*.085f,spread*3.52f,.25f,Foam,fade);
                for(int i=0;i<24;i++)
                {
                    Vector3 dir=Radial(i*2.4f);
                    float s=Ease((t-.13f*Hash(i))/.18f)*fade;
                    Crystal(foot+dir*(.36f+1.85f*Hash(i)),(dir*1.15f+Up*(.65f+1.62f*Hash(-i)))*s,.28f*s,i);
                }
                for(int i=0;i<61;i++)
                {
                    Vector3 dir=Radial(i*2.4f);
                    Vector3 p=center+dir*(.71f+t*(2f+Hash(i)*5f))+Up*t*(Hash(i+31)*7f-8f*t);
                    Crystal(p,(dir*Mathf.Cos(i+t*15)+Up*Mathf.Sin(i+t*15))*.48f*fade,.089f*fade,i);
                }
            }
            Illuminate(center,Foam,(3f+ice*2f)*fade,6f);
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

        void Rift()
        {
            float age=_hero.RitualAge, t=_hero.ImpactAge, fall=_hero.Drop;
            float fade=1f-Ease((t-.46f)/.82f);
            float spread=Ease(age/.56f);
            Vector3 ground=_hero.Epicenter, core=ground+Up*(_hero.Altitude+1f);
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
                    Pair(j==0,p,tangent*((.054f+.095f*fall)*(1-u)*fade),u,5,i,Basalt*.23f,1);
                }
                float surge=Ease((t-.06f*Hash(i))/.19f);
                Vector3 basePoint=ground+dir*(distance*.75f);
                if ((basePoint-_hero.Anchor).sqrMagnitude<2.3f) continue;
                float tall=(.42f*spread+surge*(.6f+Hash(i)*1.48f))*fade;
                Quaternion angle=Quaternion.LookRotation(dir)*Quaternion.Euler(-26f*fade,0f,10f*fade);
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
                    float pull = Ease((age-.25f)/.86f)*(1f-fall);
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
                float r=.14f+Hash(i+138)*.45f;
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
                p+=Up*(Mathf.Sign(y)*arc*(.38f+.52f*fall));
                if (t>=0f)
                {
                    Vector3 debris=ground+dir*(.65f+Ease(t/.72f)*(1.25f+Hash(i+32)*4.42f));
                    debris+=Up*(Mathf.Max(-r, .68f+t*(Hash(i)*8f-10f*t))-.45f*(1f-fade));
                    p=Vector3.Lerp(p,debris,Ease(t/.11f));
                    r*=.78f*fade;
                }
                float spin=(age+Mathf.Max(0,t)*2f)*(68f+Hash(i)*120f);
                Slab(p,new Vector3(r,r*.79f,r*1.21f),Quaternion.Euler(spin,i*91f,spin*.7f),i,i%3==0?Basalt:Shale);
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
