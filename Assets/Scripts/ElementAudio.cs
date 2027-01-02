using UnityEngine;

namespace Emberstep
{
    /// <summary>Build stereo one-shots for stone, water and lightning once at startup.</summary>
    internal sealed class ElementAudio
    {
        internal enum Cue { Wall, Split, Fall, Collision, Lash, Swell, Break, Ice, Charge, Arc, Bolt, Thunder }
        const int Rate = 32000;
        readonly AudioClip[] _clips = new AudioClip[(int)Cue.Thunder+1];
        readonly AudioSource[] _voices = new AudioSource[ShortVoices + 2];
        // Keep the two long thunder tails out of the short-effect rotation.
        const int ShortVoices = 9;
        int _voice, _thunder;
        internal bool ThunderPlaying => _voices[ShortVoices].isPlaying || _voices[ShortVoices + 1].isPlaying;

        public ElementAudio(GameObject owner)
        {
            for (int i=0; i<_voices.Length; i++)
            {
                var source = owner.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                _voices[i] = source;
            }
            for (int k=0;k<_clips.Length;k++) _clips[k] = Render((Cue)k);
        }

        public void Play(Cue cue, float gain, float pitch = 1f)
        {
            AudioSource source;
            if (cue == Cue.Thunder)
            {
                source = _voices[ShortVoices + _thunder];
                _thunder = 1 - _thunder;
                _voices[ShortVoices + _thunder].volume *= .36f;
            }
            else source = _voices[_voice++ % ShortVoices];
            source.clip = _clips[(int)cue];
            source.volume = gain;
            source.pitch = pitch * (cue == Cue.Bolt || cue == Cue.Arc ? 1f + .055f * (_voice % 5 - 2) : 1f);
            source.panStereo = cue == Cue.Bolt ? (_voice%2 == 0 ? .26f : -.26f) : 0f;
            source.Play();
        }

        public void Stop()
        {
            foreach (var source in _voices) source.Stop();
            _voice = _thunder = 0;
        }
        public void Pause(bool paused)
        {
            foreach (var source in _voices)
                if (paused) source.Pause(); else source.UnPause();
        }

        public void Dispose() { foreach (var clip in _clips) Object.Destroy(clip); }

        static AudioClip Render(Cue cue)
        {
            if (cue < Cue.Lash || cue >= Cue.Charge)
            {
                var data = StoneStorm.Render(cue, Rate);
                var sound = AudioClip.Create("Element_"+cue, data.Length/2, 2, Rate, false);
                sound.SetData(data,0);
                return sound;
            }
            bool rise = cue == Cue.Swell, ice = cue == Cue.Ice;
            float seconds = cue switch {
                Cue.Break => 1.91f, Cue.Swell => 1.67f, Cue.Lash => .82f, _ => .94f };
            int count = (int)(seconds * Rate);
            var stereo = new float[count*2];
            var rng = new System.Random(3445 + (int)cue);
            float Rand() => (float)rng.NextDouble();

            // Shared low end, independent filtered noise and granular transients on either side.
            for (int ear=0;ear<2;ear++)
            {
                float sub=0, body=0, mid=0;
                for(int i=0;i<count;i++)
                {
                    float t=i/(float)Rate, u=t/seconds;
                    float n=Rand()*2-1;
                    mid += .37f*(n-mid);
                    body +=  .091f*(mid-body);
                    sub += .013f*(body-sub);
                    float pressure = rise ? .16f+.83f*u*u : Mathf.Exp(-u*3.2f);
                    float rush = body*1.12f+mid*.23f+n*.042f;
                    if (rise) rush *= .82f+.12f*Mathf.Sin(41*t)+.06f*Mathf.Cos(66*t);
                    if (cue == Cue.Lash) rush = body*.72f+mid*.15f;
                    float signal = rush*pressure;
                    if (cue==Cue.Break) signal += sub*2.7f*pressure+body*.8f*Mathf.Exp(-t*9);
                    if (cue==Cue.Lash)
                    {
                        float crest = Mathf.Exp(-Mathf.Abs(t-.34f)*11);
                        signal = signal*.15f + (sub*2.6f+body*1.35f+mid*.42f)*crest;
                    }
                    stereo[2*i+ear] = ice ? mid*.36f*Mathf.Exp(-t*19) : signal;
                }
            }

            // Small impacts use short inharmonic resonances. Liquid cavities chirp upward as they collapse.
            int grains=ice?68:1120;
            for(int k=0;k<grains;k++)
            {
                float when = Rand();
                if (!rise) when *= when;
                if (cue==Cue.Lash) when=.21f+when*.73f;
                if (!ice && k%3==0) when=Mathf.Clamp01(.46f+Rand()*.49f);
                int start=(int)(count*when*.95f);
                float pan=Rand(), size=Rand();
                float pitch=ice?1750+5300*size:289+2050*size*size;
                float amp=(ice?.26f:.118f)*(rise?.26f+.74f*when:1f-.78f*when);
                if (cue==Cue.Lash) amp *= 1.45f;
                int length=Mathf.Min(count-start,(int)(Rate*(ice?.13f:.019f)*(1.14f-size*.62f)));
                float angle=0;
                for(int i=0;i<length;i++)
                {
                    float t=i/(float)length;
                    angle+=6.2831853f/Rate*pitch*(ice?1f:1f+1.78f*t);
                    float grit=Rand()-.5f;
                    float ring=Mathf.Sin(angle)+.53f*Mathf.Sin(angle*1.72f);
                    float hit=amp*(ring+grit*.34f)*Mathf.Exp(-t*5);
                    stereo[(start+i)*2]+=hit*(1-pan);
                    stereo[(start+i)*2+1]+=hit*pan;
                }
            }
            for(int i=0;i<count*2;i++)
            {
                float echo=i>5376?stereo[i-5375]*.21f+stereo[i-3840]*.19f:0;
                float fade=Mathf.Min(1f,Mathf.Min(i/180f,(count*2-i)/(rise?8500f:5100f)));
                stereo[i]=(float)System.Math.Tanh((stereo[i]+echo)*(ice?1.23f:1.45f))*fade;
            }
            var clip=AudioClip.Create("Element_"+cue,count,2,Rate,false);
            clip.SetData(stereo,0);
            return clip;
        }
    }
}
