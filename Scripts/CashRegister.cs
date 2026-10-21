using Godot;
using System;

public partial class CashRegister : StaticBody3D, IDamageable
{
    [Export] public int CashAmount = 30;
    private bool _isEmptied = false;
    private AudioStreamPlayer3D _audioPlayer;

    public override void _Ready()
    {
        AddToGroup("CashRegisters");

        _audioPlayer = new AudioStreamPlayer3D
        {
            UnitSize = 10.0f,
            MaxDistance = 35.0f,
            VolumeDb = 2.0f,
            Bus = "SFX",
            Stream = GenerateCashBell()
        };
        AddChild(_audioPlayer);
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        if (_isEmptied) return;

        if (GameManager.Instance != null && 
            GameManager.Instance.CurrentPhase != GamePhase.Shopping && 
            GameManager.Instance.CurrentPhase != GamePhase.BattleTransition &&
            GameManager.Instance.CurrentPhase != GamePhase.BattleRoyale)
        {
            return;
        }

        _isEmptied = true;

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcOnRegisterRobbed));
        }
        else
        {
            RpcOnRegisterRobbed();
        }

        // Reward the attacker
        if (source is PlayerController player && GodotObject.IsInstanceValid(player))
        {
            player.AddMoney(CashAmount);
            FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.8f, $"+${CashAmount} REGISTER CASH! 💵", UITheme.FreshGreen, 48);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcOnRegisterRobbed()
    {
        _isEmptied = true;
        _audioPlayer?.Play();

        // Shake register screen
        var screen = GetNodeOrNull<Node3D>("RegisterScreen");
        if (screen != null)
        {
            var tween = CreateTween();
            Vector3 origPos = screen.Position;
            tween.TweenProperty(screen, "position", origPos + new Vector3(0, 0.08f, -0.05f), 0.08f);
            tween.TweenProperty(screen, "position", origPos, 0.12f);
        }

        // Golden spark / dollar burst
        SpawnDollarSparks(GlobalPosition + Vector3.Up * 1.5f);
    }

    private void SpawnDollarSparks(Vector3 pos)
    {
        var root = new Node3D { Name = "DollarSparks" };
        GetTree().CurrentScene?.AddChild(root);
        root.GlobalPosition = pos;

        var particles = new CpuParticles3D
        {
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 24,
            Lifetime = 0.85f,
            Direction = Vector3.Up,
            Spread = 80.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 5.5f,
            Gravity = new Vector3(0, -7.5f, 0)
        };

        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.25f, 0.95f, 0.45f),
            EmissionEnabled = true,
            Emission = new Color(0.3f, 1.0f, 0.5f),
            EmissionEnergyMultiplier = 2.5f
        };
        var boxMesh = new BoxMesh { Size = new Vector3(0.08f, 0.04f, 0.12f), Material = mat };
        particles.Mesh = boxMesh;
        root.AddChild(particles);

        root.GetTree().CreateTimer(1.2f).Connect(SceneTreeTimer.SignalName.Timeout, Callable.From(root.QueueFree));
    }

    private static AudioStreamWav GenerateCashBell()
    {
        int sampleRate = 22050;
        float duration = 0.5f;
        int numSamples = (int)(sampleRate * duration);
        byte[] data = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float progress = t / duration;
            float env = Mathf.Exp(-progress * 6.0f);

            // Bright bell harmonics: 1760Hz (A6) and 3520Hz (A7) with metallic ring
            float f1 = 1760f;
            float f2 = 2640f;
            float bell = (Mathf.Sin(t * Mathf.Tau * f1) * 0.7f + Mathf.Sin(t * Mathf.Tau * f2) * 0.3f) * env;

            // Initial drawer latch click at t < 0.04s
            float click = 0f;
            if (t < 0.04f)
            {
                click = (float)GD.RandRange(-0.4, 0.4) * (1.0f - t / 0.04f);
            }

            float sample = (bell * 0.85f + click * 0.25f);
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue * 0.85f);
            data[i * 2] = (byte)(pcm & 0xFF);
            data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Data = data
        };
    }
}
