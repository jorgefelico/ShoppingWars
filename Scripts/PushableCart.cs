using Godot;
using System.Collections.Generic;

public partial class PushableCart : CharacterBody3D, IInteractable, IDamageable
{
    [Export] public PackedScene CartModelScene;
    [Export] public float ModelScale = 1.05f;
    [Export] public int RamDamage = 25;
    [Export] public float KnockbackForce = 12.0f;

    public string HoverText { get; set; } = "🛒 Push Shopping Cart (Hold Handle)";
    public MeshInstance3D Outline { get; set; }
    public Label3D HoverLabel { get; set; }

    private PlayerController _pusher;
    public PlayerController Pusher => _pusher;

    private Vector3 _freeRollVelocity = Vector3.Zero;
    private readonly Dictionary<ulong, float> _ramCooldowns = new();
    private Node3D _cartVisuals;
    private AudioStreamPlayer3D _rattlePlayer;
    private AudioStreamPlayer3D _crashPlayer;
    private CpuParticles3D _sparkParticles;
    private float _networkSyncTimer = 0f;
    private int _health = 100;
    private bool _isDestroyed = false;

    public override void _Ready()
    {
        AddToGroup("PushableCarts");
        CollisionLayer = 1; // World / solid layer
        CollisionMask = 3;  // World + Players

        BuildCartVisuals();
        SetupCollision();
        InitializeAudio();

        if (CartModelScene == null && ResourceLoader.Exists("res://Models/cart.tscn"))
        {
            CartModelScene = GD.Load<PackedScene>("res://Models/cart.tscn");
        }
    }

    private void SetupCollision()
    {
        var col = new CollisionShape3D();
        col.Shape = new CylinderShape3D
        {
            Radius = 0.44f,
            Height = 1.05f
        };
        col.Position = new Vector3(0, 0.55f, 0);
        AddChild(col);
    }

    private void BuildCartVisuals()
    {
        _cartVisuals = new Node3D { Name = "CartVisuals" };
        AddChild(_cartVisuals);

        bool modelLoaded = false;
        var sceneToLoad = CartModelScene ?? (ResourceLoader.Exists("res://Models/cart.tscn") ? GD.Load<PackedScene>("res://Models/cart.tscn") : null);
        if (sceneToLoad != null)
        {
            try
            {
                var instance = sceneToLoad.Instantiate<Node3D>();
                if (instance != null)
                {
                    instance.Name = "CartModel";
                    _cartVisuals.AddChild(instance);
                    instance.RotationDegrees = new Vector3(0, 90, 0);
                    instance.Scale = new Vector3(ModelScale, ModelScale, ModelScale);
                    instance.Position = new Vector3(0, -0.245f * (ModelScale / 1.05f), -0.022f * (ModelScale / 1.05f));
                    ApplyStylizedMaterials(instance);
                    modelLoaded = true;
                }
            }
            catch (System.Exception ex)
            {
                GD.PrintErr($"[PushableCart] Error loading model: {ex.Message}");
            }
        }

        if (!modelLoaded)
        {
            BuildProceduralCartMesh(_cartVisuals);
        }

        // Ram sparks
        _sparkParticles = new CpuParticles3D
        {
            Name = "SparkParticles",
            Emitting = false,
            Amount = 20,
            Lifetime = 0.35f,
            OneShot = true,
            Explosiveness = 0.85f,
            Direction = new Vector3(0, 0.4f, 1.0f),
            Spread = 45.0f,
            InitialVelocityMin = 3.0f,
            InitialVelocityMax = 6.0f,
            Gravity = new Vector3(0, -9.8f, 0),
            Position = new Vector3(0, 0.35f, -0.4f)
        };
        var sparkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.85f, 0.2f),
            EmissionEnabled = true,
            Emission = new Color(3.5f, 2.5f, 0.2f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _sparkParticles.Mesh = new SphereMesh
        {
            Radius = 0.025f,
            Height = 0.05f,
            Material = sparkMat
        };
        AddChild(_sparkParticles);
    }

    private void ApplyStylizedMaterials(Node3D modelRoot)
    {
        var chromeMetal = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.88f, 0.90f, 0.93f),
            Metallic = 0.95f,
            Roughness = 0.18f
        };
        var plasticHandle = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.55f, 0.92f), // Retail blue handle
            Metallic = 0.05f,
            Roughness = 0.35f
        };

        ApplyMaterialRecursive(modelRoot, chromeMetal, plasticHandle);
    }

    private void ApplyMaterialRecursive(Node node, Material chrome, Material plastic)
    {
        if (node is MeshInstance3D meshInst)
        {
            string name = meshInst.Name.ToString().ToLowerInvariant();
            if (name.Contains("handle") || name.Contains("plastic"))
                meshInst.MaterialOverride = plastic;
            else
                meshInst.MaterialOverride = chrome;
        }

        foreach (Node child in node.GetChildren())
        {
            ApplyMaterialRecursive(child, chrome, plastic);
        }
    }

    private void BuildProceduralCartMesh(Node3D parent)
    {
        var chromeMetal = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.88f, 0.92f),
            Metallic = 0.9f,
            Roughness = 0.22f
        };
        var chassis = new MeshInstance3D
        {
            Name = "Chassis",
            Mesh = new BoxMesh { Size = new Vector3(0.72f, 0.08f, 1.15f) },
            Position = new Vector3(0, 0.18f, 0),
            MaterialOverride = chromeMetal
        };
        parent.AddChild(chassis);

        var basketNode = new Node3D { Name = "Basket", Position = new Vector3(0, 0.62f, 0) };
        parent.AddChild(basketNode);

        basketNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.02f, 1.05f) },
            MaterialOverride = chromeMetal
        });
        basketNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.02f, 0.52f, 1.05f) },
            Position = new Vector3(-0.34f, 0.26f, 0),
            MaterialOverride = chromeMetal
        });
        basketNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.02f, 0.52f, 1.05f) },
            Position = new Vector3(0.34f, 0.26f, 0),
            MaterialOverride = chromeMetal
        });
        basketNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.44f, 0.02f) },
            Position = new Vector3(0, 0.22f, -0.52f),
            MaterialOverride = chromeMetal
        });
        basketNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.56f, 0.02f) },
            Position = new Vector3(0, 0.28f, 0.52f),
            MaterialOverride = chromeMetal
        });
    }

    private void InitializeAudio()
    {
        _rattlePlayer = new AudioStreamPlayer3D
        {
            Name = "RattlePlayer",
            UnitSize = 10.0f,
            MaxDistance = 30.0f,
            VolumeDb = -6.0f,
            Bus = "SFX"
        };
        _rattlePlayer.Stream = GenerateRattleWav();
        AddChild(_rattlePlayer);

        _crashPlayer = new AudioStreamPlayer3D
        {
            Name = "CrashPlayer",
            UnitSize = 16.0f,
            MaxDistance = 40.0f,
            VolumeDb = 2.0f,
            Bus = "SFX"
        };
        _crashPlayer.Stream = GenerateCrashWav();
        AddChild(_crashPlayer);
    }

    private static AudioStreamWav GenerateRattleWav()
    {
        const int sampleRate = 44100;
        const float duration = 1.0f;
        int sampleCount = (int)(sampleRate * duration);
        byte[] data = new byte[sampleCount * 2];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float clickPattern = Mathf.Sin(t * Mathf.Tau * 22.0f);
            float click = (clickPattern > 0.85f ? 0.35f : 0f) * Mathf.Sin(t * Mathf.Tau * 900.0f);

            float squeakCycle = t % 0.32f;
            float squeak = 0f;
            if (squeakCycle < 0.06f)
            {
                float freq = Mathf.Lerp(1900f, 2500f, squeakCycle / 0.06f);
                squeak = Mathf.Sin(squeakCycle * Mathf.Tau * freq) * (1f - squeakCycle / 0.06f) * 0.3f;
            }

            float sample = Mathf.Clamp(click + squeak, -1f, 1f);
            short val = (short)(sample * 32767f);
            data[i * 2] = (byte)(val & 0xFF);
            data[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            LoopEnd = sampleCount,
            Data = data
        };
    }

    private static AudioStreamWav GenerateCrashWav()
    {
        const int sampleRate = 44100;
        const float duration = 0.6f;
        int sampleCount = (int)(sampleRate * duration);
        byte[] data = new byte[sampleCount * 2];
        var rng = new RandomNumberGenerator();

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float decay = Mathf.Exp(-t * 9.0f);

            float bassThump = Mathf.Sin(t * Mathf.Tau * 80.0f) * 0.45f;
            float metalClang = Mathf.Sin(t * Mathf.Tau * 720.0f) * 0.4f + Mathf.Sin(t * Mathf.Tau * 1500.0f) * 0.25f;
            float noise = rng.RandfRange(-0.3f, 0.3f);

            float sample = Mathf.Clamp((bassThump + metalClang + noise) * decay, -1f, 1f);
            short val = (short)(sample * 32767f);
            data[i * 2] = (byte)(val & 0xFF);
            data[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Data = data
        };
    }

    public void Interact(PlayerController player)
    {
        if (_pusher == player)
        {
            player.ReleasePushedCart(shoveImpulse: true);
        }
        else if (_pusher == null && player.CurrentPushedCart == null)
        {
            if (Multiplayer.HasMultiplayerPeer())
            {
                Rpc(nameof(RpcSyncPushCart), player.GetPath());
            }
            else
            {
                StartPushing(player);
            }
        }
    }

    public void StartPushing(PlayerController player)
    {
        if (player == null || !GodotObject.IsInstanceValid(player)) return;

        _pusher = player;
        _freeRollVelocity = Vector3.Zero;
        player.OnCartGrabbed(this);

        if (_rattlePlayer != null && !_rattlePlayer.Playing)
        {
            _rattlePlayer.Play();
        }

        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.4f, "CART ATTACHED!", UITheme.FreshGreen, 36);
        HoverText = "🛒 Release Cart [E] or Push [Space]";
    }

    public void Release(Vector3 shoveVelocity)
    {
        var prevPusher = _pusher;
        _pusher = null;
        _freeRollVelocity = shoveVelocity;

        if (prevPusher != null && GodotObject.IsInstanceValid(prevPusher))
        {
            prevPusher.OnCartReleased();
        }

        HoverText = "🛒 Push Shopping Cart (Hold Handle)";

        if (shoveVelocity.LengthSquared() > 4.0f)
        {
            _crashPlayer?.Play();
            FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.2f, "CART SHOVE!", UITheme.FlyerYellow, 32);
        }

        if (Multiplayer.HasMultiplayerPeer() && (Multiplayer.IsServer() || (prevPusher != null && prevPusher.IsMultiplayerAuthority())))
        {
            Rpc(nameof(RpcSyncReleaseCart), shoveVelocity);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        // Decrement ram cooldowns
        var expiredKeys = new List<ulong>();
        foreach (var kvp in _ramCooldowns)
        {
            float updated = kvp.Value - (float)delta;
            if (updated <= 0f) expiredKeys.Add(kvp.Key);
            else _ramCooldowns[kvp.Key] = updated;
        }
        foreach (var k in expiredKeys) _ramCooldowns.Remove(k);

        if (_pusher != null && GodotObject.IsInstanceValid(_pusher) && !_pusher.Health.IsDead)
        {
            // Positioned immediately in front of pushing player
            Vector3 forward = -_pusher.Head.GlobalBasis.Z;
            forward.Y = 0;
            if (forward.LengthSquared() > 0.001f)
            {
                forward = forward.Normalized();
                Rotation = new Vector3(0, Mathf.Atan2(forward.X, forward.Z) + Mathf.Pi, 0);
            }

            Vector3 targetPos = _pusher.GlobalPosition + forward * 1.45f;
            targetPos.Y = _pusher.GlobalPosition.Y; // keep grounded

            Vector3 targetVel = (targetPos - GlobalPosition) / (float)delta;
            targetVel.Y = 0;
            Velocity = targetVel;

            MoveAndSlide();

            float speed = _pusher.Velocity.Length();
            if (_rattlePlayer != null)
            {
                if (speed > 0.4f)
                {
                    if (!_rattlePlayer.Playing) _rattlePlayer.Play();
                    _rattlePlayer.VolumeDb = Mathf.LinearToDb(Mathf.Clamp(speed / 9.0f, 0.08f, 1.0f));
                    _rattlePlayer.PitchScale = Mathf.Clamp(0.85f + (speed / 10.0f) * 0.45f, 0.85f, 1.45f);
                }
                else
                {
                    if (_rattlePlayer.Playing) _rattlePlayer.Stop();
                }
            }

            // Ramming collisions while being pushed
            if (speed > 2.2f)
            {
                CheckRammingCollisions(forward, speed, _pusher);
            }

            // Sync transform periodically
            if (Multiplayer.HasMultiplayerPeer() && _pusher.IsMultiplayerAuthority())
            {
                _networkSyncTimer += (float)delta;
                if (_networkSyncTimer >= 0.066f) // ~15Hz
                {
                    _networkSyncTimer = 0f;
                    Rpc(nameof(RpcSyncTransform), GlobalPosition, Rotation, Velocity);
                }
            }
        }
        else if (_freeRollVelocity.LengthSquared() > 0.05f)
        {
            // Free rolling after being shoved
            Velocity = new Vector3(_freeRollVelocity.X, -9.8f, _freeRollVelocity.Z);
            MoveAndSlide();

            float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
            if (_rattlePlayer != null)
            {
                if (horizSpeed > 0.3f)
                {
                    if (!_rattlePlayer.Playing) _rattlePlayer.Play();
                    _rattlePlayer.VolumeDb = Mathf.LinearToDb(Mathf.Clamp(horizSpeed / 8.0f, 0.08f, 1.0f));
                    _rattlePlayer.PitchScale = Mathf.Clamp(0.85f + (horizSpeed / 10.0f) * 0.45f, 0.85f, 1.4f);
                }
                else if (_rattlePlayer.Playing)
                {
                    _rattlePlayer.Stop();
                }
            }

            // Ramming collisions during free roll
            if (horizSpeed > 2.5f)
            {
                Vector3 rollDir = new Vector3(_freeRollVelocity.X, 0, _freeRollVelocity.Z).Normalized();
                CheckRammingCollisions(rollDir, horizSpeed, null);
            }

            // Floor friction deceleration
            _freeRollVelocity = _freeRollVelocity.MoveToward(Vector3.Zero, 8.5f * (float)delta);

            // Wall bounce or stop
            if (GetSlideCollisionCount() > 0)
            {
                for (int i = 0; i < GetSlideCollisionCount(); i++)
                {
                    var col = GetSlideCollision(i);
                    if (col.GetCollider() is not IDamageable)
                    {
                        _freeRollVelocity = Vector3.Zero;
                        _crashPlayer?.Play();
                        break;
                    }
                }
            }
        }
        else
        {
            if (_rattlePlayer != null && _rattlePlayer.Playing)
            {
                _rattlePlayer.Stop();
            }

            if (!IsOnFloor())
            {
                Velocity = new Vector3(0, -9.8f, 0);
                MoveAndSlide();
            }
        }
    }

    private void CheckRammingCollisions(Vector3 ramDir, float speed, PlayerController instigator)
    {
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D col = GetSlideCollision(i);
            Node collider = col.GetCollider() as Node;
            if (collider == null || collider == this || collider == instigator) continue;

            ulong instanceId = collider.GetInstanceId();
            if (_ramCooldowns.ContainsKey(instanceId)) continue;

            if (collider is IDamageable damageable)
            {
                _ramCooldowns[instanceId] = 0.65f;
                damageable.TakeDamage(RamDamage, instigator);

                _crashPlayer?.Play();
                _sparkParticles?.Restart();

                FloatingDamageNumber.Spawn(this, col.GetPosition() + Vector3.Up * 1.2f, RamDamage, "RAM!");

                if (collider is PlayerController victimPlayer)
                {
                    victimPlayer.ApplyKnockback(ramDir * KnockbackForce + Vector3.Up * 3.5f);
                    victimPlayer.KnockDropItem();
                    ManagerAnnouncer.Instance?.AnnounceCartRam(victimPlayer.PlayerName);
                }

                // If freely rolling, bounce and stop
                if (instigator == null)
                {
                    _freeRollVelocity = Vector3.Zero;
                }
                return;
            }
        }
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        if (_isDestroyed) return;
        _health -= amount;
        _crashPlayer?.Play();
        _sparkParticles?.Restart();

        if (_health <= 0)
        {
            _isDestroyed = true;
            if (_pusher != null)
            {
                Release(Vector3.Zero);
            }
            FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.2f, "CART BROKEN!", UITheme.ActionRed, 40);
        }
    }

    #region Multiplayer Synchronization

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncPushCart(NodePath playerPath)
    {
        var player = GetNodeOrNull<PlayerController>(playerPath);
        if (player != null)
        {
            StartPushing(player);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncReleaseCart(Vector3 shoveVel)
    {
        Release(shoveVel);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcSyncTransform(Vector3 pos, Vector3 rot, Vector3 vel)
    {
        if (_pusher != null && _pusher.IsMultiplayerAuthority()) return;
        GlobalPosition = GlobalPosition.Lerp(pos, 0.35f);
        Rotation = rot;
        Velocity = vel;
    }

    #endregion
}
