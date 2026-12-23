using System;
using UnityEngine;

internal sealed class FabricAudio : IDisposable
{
    sealed class Takes
    {
        readonly AudioClip[] clips;
        int previous = -1;

        public Takes(string name)
        {
            clips = new[] { Load(name), Load(name+"2"), Load(name+"3") };
        }

        public AudioClip Next(System.Random random)
        {
            previous = previous < 0 ? random.Next(3) : (previous+1+random.Next(2))%3;
            return clips[previous];
        }
    }

    readonly System.Random random = new System.Random();
    readonly Takes grip = new Takes("Pinch"), release = new Takes("Release"), tear = new Takes("Snap");
    readonly AudioClip silk = Load("Rub"), skirt = Load("SkirtRub");
    readonly AudioSource music, friction, accents;
    bool started, stocking, paused;
    float speed, tension, duck;
    public float Music { get; set; } = .34f;
    public float Effects
    {
        get => accents.volume;
        set => accents.volume = Mathf.Clamp01(value);
    }

    static AudioClip Load(string name)
    {
        var clip = Resources.Load<AudioClip>("Stockings/"+name);
        if (!clip) throw new InvalidOperationException("Missing audio clip: "+name);
        return clip;
    }

    static AudioSource Channel(Camera camera,bool loop)
    {
        var source = camera.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0;
        source.loop = loop;
        return source;
    }

    public FabricAudio(Camera camera)
    {
        accents = Channel(camera,false);
        Effects = .80f;
        friction = Channel(camera,true);
        music = Channel(camera,true);
        music.clip = Load("Moonroom");
        music.volume = 0;
    }

    // WebGL audio is unlocked by a user gesture. Never restart the score
    // on subsequent clicks, and preserve its position when muted.
    public void Unlock() => started = true;

    public void Begin(bool isStocking)
    {
        started = true;
        stocking = isStocking;
        tension = speed = 0;
        friction.Stop();
        friction.clip = stocking ? silk : skirt;
        friction.time = (float)random.NextDouble()*friction.clip.length*.90f;
        friction.volume = 0;
        if (Effects > 0) accents.PlayOneShot(grip.Next(random),stocking ? .39f : .91f);
    }

    public void Drag(float screenSpeed,float load,float dt)
    {
        tension = Mathf.Clamp01(load);
        float target = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.008f,.72f,screenSpeed));
        speed = Mathf.Lerp(speed,target,1-Mathf.Exp(-(target>speed ? 32 : 16)*dt));
    }

    public void End(bool torn,bool pinned=false)
    {
        if (Effects <= 0) return;
        if (torn)
        {
            // The recording has three clusters timed to the propagating tear.
            accents.PlayOneShot(tear.Next(random),.255f);
            friction.volume *= .25f;
            speed = 0;
            duck = 1;
        }
        else if (pinned) accents.PlayOneShot(grip.Next(random),.54f);
        else accents.PlayOneShot(release.Next(random),stocking ? .10f+.24f*tension : .33f+.16f*speed);
    }

    public void Tick(float dt,bool held)
    {
        if (held || friction.volume>0)
        {
            if (!held) speed *= Mathf.Exp(-35*dt);
            float gain = Effects*Mathf.Sqrt(speed)*(stocking ? .115f+.105f*tension : .68f);
            friction.pitch = (stocking ? .91f+.18f*tension : .79f)+.21f*speed;
            float level = Mathf.Lerp(friction.volume,gain,1-Mathf.Exp(-48*dt));
            friction.volume = level>.003f ? level : 0;
            if (level>.003f)
            {
                if (!friction.isPlaying) friction.Play();
            }
            else if (friction.isPlaying) friction.Stop();
        }

        if (!started) return;
        duck = Mathf.Lerp(duck,held && Effects>0 ? .58f : 0,1-Mathf.Exp(-3.4f*dt));
        float target = Music*.57f*(1-.15f*duck);
        float current=music.volume;
        if (Mathf.Abs(target-current)>.0001f)
            music.volume = Mathf.Lerp(current,target,1-Mathf.Exp(-(target>current ? 3 : 10)*dt));
        if (target>0 && !music.isPlaying)
        {
            if (paused) music.UnPause();
            else music.Play();
            paused = false;
        }
        else if (target==0 && music.volume<.001f && music.isPlaying)
        {
            music.Pause();
            paused = true;
        }
    }

    public void Cancel()
    {
        speed = tension = 0;
        friction.Stop();
        friction.volume = 0;
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(music);
        UnityEngine.Object.Destroy(friction);
        UnityEngine.Object.Destroy(accents);
    }
}
