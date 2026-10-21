using Godot;
using System;

public partial class BoomboxLure : Node3D
{
    private float _duration = 8.0f;
    private float _lureIntervalTimer = 0f;
    private OmniLight3D _discoLight;
    private AudioStreamPlayer3D _musicPlayer;

    public override void _Ready()
    {
        // Visual pulsing disco light
        _discoLight = new OmniLight3D
        {
            LightColor = new Color(0.95f, 0.2f, 0.85f),
            LightEnergy = 3.5f,
            OmniRange = 6.0f
        };
        AddChild(_discoLight);

        // Music player with jaunty synth loop
        _musicPlayer = new AudioStreamPlayer3D
        {
            UnitSize = 14.0f,
            MaxDistance = 45.0f,
            VolumeDb = 4.0f,
            Bus = "SFX",
            Stream = GenerateDiscoGroove()
        };
        AddChild(_musicPlayer);
        _musicPlayer.Play();

        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 0.9f, "🎶 PARTY TIME! 🎶", new Color(1.0f, 0.4f, 0.9f), 46);

        // Trigger immediate lure
        TriggerLure();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _duration -= dt;
        if (_duration <= 0f)
        {
            QueueFree();
            return;
        }

        // Pulse disco light colors
        if (_discoLight != null)
        {
            float hue = Mathf.Wrap((8.0f - _duration) * 0.4f, 0f, 1f);
            _discoLight.LightColor = Color.FromHsv(hue, 0.85f, 1.0f);
            _discoLight.LightEnergy = 2.0f + Mathf.Sin((8.0f - _duration) * 12.0f) * 1.5f;
        }

        _lureIntervalTimer += dt;
        if (_lureIntervalTimer >= 1.5f)
        {
            _lureIntervalTimer = 0f;
            TriggerLure();
        }
    }

    private void TriggerLure()
    {
        // Alert all Groomba robots within 28m
        Groomba.NotifyDisturbance(this, GlobalPosition, null);

        // Alert Cartsferatu if nearby
        var carts = GetTree().GetNodesInGroup("Hazards");
        foreach (Node cart in carts)
        {
            if (cart is PossessedCart pc && pc.GlobalPosition.DistanceTo(GlobalPosition) < 28.0f)
            {
                // Draw cart towards the boombox
                pc.SetTarget(GlobalPosition);
            }
        }
    }

    private static AudioStreamWav GenerateDiscoGroove()
    {
        int sampleRate = 22050;
        float duration = 1.6f; // Looping 1.6s funky synth riff
        int numSamples = (int)(sampleRate * duration);
        byte[] data = new byte[numSamples * 2];

        float[] notes = { 220f, 261.63f, 293.66f, 329.63f, 392f, 440f, 523.25f, 440f };

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            int step = (int)(t * 8.0f) % notes.Length;
            float freq = notes[step];
            float noteT = (t * 8.0f) % 1.0f;
            float noteEnv = Mathf.Clamp(1.0f - noteT * 0.9f, 0f, 1f);

            // Bouncy synth bass + melody
            float bassFreq = freq * 0.5f;
            float bass = Mathf.Sin(t * Mathf.Tau * bassFreq) * 0.5f;
            float melody = (Mathf.Sin(t * Mathf.Tau * freq) + Mathf.Sin(t * Mathf.Tau * freq * 2.01f) * 0.3f) * noteEnv;
            // Kick drum on quarters
            float kickEnv = Mathf.Exp(-((t * 2.0f) % 1.0f) * 12f);
            float kick = Mathf.Sin(t * Mathf.Tau * 65f) * kickEnv * 0.7f;

            float sample = (bass * 0.4f + melody * 0.45f + kick * 0.4f) * 0.85f;
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue * 0.85f);
            data[i * 2] = (byte)(pcm & 0xFF);
            data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Data = data,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            LoopEnd = numSamples
        };
    }

    public static BoomboxLure Spawn(Node context, Vector3 pos)
    {
        if (context == null || !GodotObject.IsInstanceValid(context)) return null;
        Node parent = context.GetTree()?.CurrentScene ?? context;
        if (parent == null) return null;

        var lure = new BoomboxLure { Name = "BoomboxLure" };
        parent.AddChild(lure);
        lure.GlobalPosition = pos;
        return lure;
    }
}
