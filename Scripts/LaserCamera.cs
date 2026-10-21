using System;
using System.Collections.Generic;
using Godot;

public partial class LaserCamera : Area3D
{
    private List<PlayerController> _trackedPlayers = new();
    private PlayerController _currentTarget = null;
    private Transform3D _initialTransform;

    [Export] private Node3D _lens;
    [Export] public float MaxRange = 22.5f;
    [Export] public float ConeHalfAngle = 11f;
    [Export] public int DamageAmount = 2;
    [Export] public float TargetHeightOffset = 0.35f; // Height offset on player (0.35 = chest/torso, 0.7 = head)
    [Export] private MeshInstance3D _laser;
    [Export] public float TrackingSpeed = 2f; // 0 = instant snap, > 0 = smooth rotation
    [Export] public bool ReturnToRest = true;
    [Export] public float RestReturnSpeed = 2.0f;

    [ExportGroup("Scanning")]
    [Export] public bool EnableScanning = true;
    [Export] public float ScanYawRange = 40.0f;     // Max degrees left/right from initial forward
    [Export] public float ScanPitchRange = 10.0f;   // Max degrees up/down
    [Export] public float ScanSpeed = 1.2f;         // How fast it pans between points
    [Export] public float ScanPauseMin = 1.5f;      // Min pause time at each vantage point (seconds)
    [Export] public float ScanPauseMax = 3.5f;      // Max pause time at each vantage point (seconds)

    private Basis _targetScanBasis;
    private float _scanPauseTimer = 0f;
    private bool _isScanningWaiting = false;

    [ExportGroup("Multiplayer & Damage")]
    [Export] public float DamageInterval = 0.5f; // Seconds between damage ticks
    private float _damageTimer = 0f;
    private Quaternion _syncRotation = Quaternion.Identity;
    private bool _syncLaserActive = false;
    private float _syncBeamLength = 0f;
    private float _currentBeamLength = 0f;

    [ExportGroup("Phase Gating")]
    [Export] public bool OnlyActiveInBattlePhase = true;
    [Export] private SpotLight3D _spotLight;
    [Export] private MeshInstance3D _visionCone;

    private float _networkSyncTimer = 0f;
    private const float NetworkSyncInterval = 0.066f; // ~15 Hz sync rate
    private Quaternion _lastSentRotation = Quaternion.Identity;
    private bool _lastSentLaserActive = false;
    private float _lastSentBeamLength = 0f;
    private float _heartbeatTimer = 0f;

    // Laser Audio Components
    private AudioStreamPlayer3D _beamAudioPlayer;
    private AudioStreamPlayer3D _lockOnAudioPlayer;
    private AudioStreamPlayer3D _zapAudioPlayer;
    private bool _wasTargetingPlayer = false;

    public bool IsActivePhase()
    {
        if (!OnlyActiveInBattlePhase || GameManager.Instance == null) return true;
        return GameManager.Instance.CurrentPhase == GamePhase.BattleRoyale;
    }

    private void UpdatePhaseVisibility(bool active)
    {
        if (_spotLight != null) _spotLight.Visible = active;
        if (_visionCone != null) _visionCone.Visible = active;
        if (!active)
        {
            if (_laser != null) _laser.Visible = false;
            if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
        }
    }

    private bool IsServer() => !Multiplayer.HasMultiplayerPeer() || Multiplayer.IsServer();

    public override void _Ready()
    {
        BodyEntered += OnBodyEntered;
        BodyExited += OnBodyExited;

        AddToGroup("LaserCameras");
        _spotLight ??= GetNodeOrNull<SpotLight3D>("SpotLight3D");
        _visionCone ??= GetNodeOrNull<MeshInstance3D>("VisionCone");

        _initialTransform = GlobalTransform;
        _targetScanBasis = _initialTransform.Basis;
        _syncRotation = _initialTransform.Basis.GetRotationQuaternion();

        UpdatePhaseVisibility(IsActivePhase());

        if (IsServer() && EnableScanning)
        {
            PickNewScanTarget();
        }

        if (_laser?.Mesh != null)
        {
            _laser.Mesh = (Mesh)_laser.Mesh.Duplicate();
        }

        if (_laser != null)
        {
            _laser.Visible = false;
        }

        InitializeAudio();
    }

    private float _blindTimer = 0f;
    public bool IsBlinded => _blindTimer > 0f;

    public void BlindCamera(float duration)
    {
        _blindTimer = duration;
        _currentTarget = null;
        _wasTargetingPlayer = false;
        _currentBeamLength = 0f;
        if (_laser != null) _laser.Visible = false;
        if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Down * 0.4f, "BLINDED!", new Color(0.7f, 0.7f, 0.7f), 38);
    }

    public override void _Process(double delta)
    {
        bool active = IsActivePhase();
        UpdatePhaseVisibility(active);

        if (IsServer()) return;

        // Smooth rotation interpolation on remote clients
        float rotLerpWeight = (float)Mathf.Clamp(delta * 20.0, 0.0, 1.0);
        Basis currentBasis = GlobalBasis;
        Basis targetBasis = new Basis(_syncRotation);
        GlobalBasis = currentBasis.Slerp(targetBasis, rotLerpWeight).Orthonormalized();

        // Update laser visuals and audio on remote clients
        if (_laser != null)
        {
            bool laserActive = active && _syncLaserActive;
            _laser.Visible = laserActive;
            if (laserActive && _syncBeamLength > 0f)
            {
                if (_laser.Mesh is CylinderMesh cyl)
                {
                    cyl.Height = _syncBeamLength;
                }
                _laser.Position = new Vector3(0, -_syncBeamLength * 0.5f, 0);
                _laser.Rotation = Vector3.Zero;

                if (_beamAudioPlayer != null && !_beamAudioPlayer.Playing)
                {
                    _beamAudioPlayer.Play();
                }
            }
            else
            {
                if (_beamAudioPlayer != null && _beamAudioPlayer.Playing)
                {
                    _beamAudioPlayer.Stop();
                }
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsServer()) return;

        bool active = IsActivePhase();
        UpdatePhaseVisibility(active);

        if (!active)
        {
            _currentTarget = null;
            _wasTargetingPlayer = false;
            _currentBeamLength = 0f;
            if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
            if (ReturnToRest)
            {
                GlobalBasis = GlobalBasis.Slerp(_initialTransform.Basis, (float)(delta * RestReturnSpeed));
            }
            SyncToClients((float)delta);
            return;
        }

        if (_blindTimer > 0f)
        {
            _blindTimer -= (float)delta;
            _currentTarget = null;
            _wasTargetingPlayer = false;
            _currentBeamLength = 0f;
            if (_laser != null) _laser.Visible = false;
            if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
            SyncToClients((float)delta);
            return;
        }

        // Clean up dead or invalid players
        _trackedPlayers.RemoveAll(p => !GodotObject.IsInstanceValid(p) || p.Health == null || p.Health.IsDead);

        // If currently locked onto a target, verify they are still valid
        if (_currentTarget != null)
        {
            Vector3 targetPos = GetPlayerTargetPosition(_currentTarget);
            float dist = (targetPos - _lens.GlobalPosition).Length();

            if (!_trackedPlayers.Contains(_currentTarget) || 
                _currentTarget.Health == null || 
                _currentTarget.Health.IsDead || 
                dist > MaxRange || 
                !HasLineOfSight(_currentTarget, out targetPos))
            {
                _currentTarget = null;
                _wasTargetingPlayer = false;
                _currentBeamLength = 0f;
                if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
                if (EnableScanning)
                {
                    PickNewScanTarget();
                }
            }
            else
            {
                TrackPlayer(_currentTarget, targetPos, delta);
                SyncToClients((float)delta);
                return;
            }
        }

        // Search for a new target inside the detection cone
        PlayerController bestTarget = null;
        Vector3 bestTargetPos = Vector3.Zero;
        float closestDist = float.MaxValue;
        Vector3 cameraForward = -GlobalTransform.Basis.Z;

        foreach (PlayerController player in _trackedPlayers)
        {
            Vector3 targetPos = GetPlayerTargetPosition(player);
            Vector3 toPlayer = targetPos - _lens.GlobalPosition;
            float dist = toPlayer.Length();

            if (dist <= MaxRange && dist < closestDist)
            {
                Vector3 dir = toPlayer.Normalized();
                float angleDegrees = Mathf.RadToDeg(cameraForward.AngleTo(dir));
                if (angleDegrees <= ConeHalfAngle)
                {
                    if (HasLineOfSight(player, out _))
                    {
                        closestDist = dist;
                        bestTarget = player;
                        bestTargetPos = targetPos;
                    }
                }
            }
        }

        if (bestTarget != null)
        {
            _currentTarget = bestTarget;
            TrackPlayer(_currentTarget, bestTargetPos, delta);
        }
        else
        {
            _wasTargetingPlayer = false;
            _currentBeamLength = 0f;
            if (_laser != null)
            {
                _laser.Visible = false;
            }
            if (_beamAudioPlayer != null && _beamAudioPlayer.Playing)
            {
                _beamAudioPlayer.Stop();
            }

            if (EnableScanning)
            {
                UpdateScan(delta);
            }
            else if (ReturnToRest)
            {
                GlobalBasis = GlobalBasis.Slerp(_initialTransform.Basis, (float)(delta * RestReturnSpeed));
            }
        }

        SyncToClients((float)delta);
    }

    private void UpdateScan(double delta)
    {
        if (_isScanningWaiting)
        {
            _scanPauseTimer -= (float)delta;
            if (_scanPauseTimer <= 0f)
            {
                PickNewScanTarget();
            }
        }
        else
        {
            GlobalBasis = GlobalBasis.Slerp(_targetScanBasis, (float)(delta * ScanSpeed)).Orthonormalized();

            Vector3 currentForward = -GlobalTransform.Basis.Z;
            Vector3 targetForward = -_targetScanBasis.Z;
            float angleDiff = Mathf.RadToDeg(currentForward.AngleTo(targetForward));

            if (angleDiff < 2.0f)
            {
                _isScanningWaiting = true;
                _scanPauseTimer = (float)GD.RandRange(ScanPauseMin, ScanPauseMax);
            }
        }
    }

    private void PickNewScanTarget()
    {
        float randomYaw = (float)GD.RandRange(-ScanYawRange, ScanYawRange);
        float randomPitch = (float)GD.RandRange(-ScanPitchRange, ScanPitchRange);

        // Pan horizontally around world Up to stay level
        Basis panned = _initialTransform.Basis.Rotated(Vector3.Up, Mathf.DegToRad(randomYaw));
        // Tilt vertically around camera's local X axis
        _targetScanBasis = panned.Rotated(panned.X.Normalized(), Mathf.DegToRad(randomPitch)).Orthonormalized();

        _scanPauseTimer = (float)GD.RandRange(ScanPauseMin, ScanPauseMax);
        _isScanningWaiting = false;
    }

    private Vector3 GetPlayerTargetPosition(PlayerController player)
    {
        return player.GlobalPosition + Vector3.Up * TargetHeightOffset;
    }

    private bool HasLineOfSight(PlayerController player, out Vector3 targetPos)
    {
        targetPos = GetPlayerTargetPosition(player);
        var spaceState = GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(_lens.GlobalPosition, targetPos);
        query.CollisionMask = 1 | 2;
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

        var result = spaceState.IntersectRay(query);
        if (result.Count > 0)
        {
            var collider = result["collider"].As<Node>();
            return collider == player;
        }

        return false;
    }

    private void TrackPlayer(PlayerController player, Vector3 targetPos, double delta)
    {
        if (!_wasTargetingPlayer)
        {
            _wasTargetingPlayer = true;
            _lockOnAudioPlayer?.Play();
            if (Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer())
            {
                Rpc(nameof(RpcPlayLockOn));
            }
        }

        // 1. Rotate the camera to face the player's chest
        Vector3 toTarget = (targetPos - GlobalPosition).Normalized();
        Vector3 up = Mathf.Abs(toTarget.Dot(Vector3.Up)) > 0.99f ? Vector3.Forward : Vector3.Up;

        if (TrackingSpeed > 0f)
        {
            Transform3D targetTransform = GlobalTransform.LookingAt(targetPos, up);
            GlobalBasis = GlobalBasis.Slerp(targetTransform.Basis, (float)(delta * TrackingSpeed));
        }
        else
        {
            LookAt(targetPos, up);
        }

        // 2. Size and position the laser beam
        Vector3 startPos = _lens.GlobalPosition;
        float beamLength = (targetPos - startPos).Length();

        if (_laser != null)
        {
            if (_laser.Mesh is CylinderMesh cyl)
            {
                cyl.Height = beamLength;
            }

            // In CameraLens, local -Y points forward. Center the cylinder at -beamLength/2 so its top cap is at Y=0 (the lens)
            _laser.Position = new Vector3(0, -beamLength * 0.5f, 0);
            _laser.Rotation = Vector3.Zero;
            _laser.Visible = true;
        }

        if (_beamAudioPlayer != null && !_beamAudioPlayer.Playing)
        {
            _beamAudioPlayer.Play();
        }

        _currentBeamLength = beamLength;

        // Apply damage server-side on an interval
        if (DamageAmount > 0)
        {
            _damageTimer -= (float)delta;
            if (_damageTimer <= 0f)
            {
                player.TakeDamage(DamageAmount, this);
                _damageTimer = DamageInterval;

                _zapAudioPlayer?.Play();
                if (Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer())
                {
                    Rpc(nameof(RpcPlayLaserZap));
                }
            }
        }
    }

    private void SyncToClients(float delta)
    {
        if (!Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer()) return;

        _networkSyncTimer += delta;
        _heartbeatTimer += delta;

        if (_networkSyncTimer < NetworkSyncInterval) return;

        Quaternion curRot = GlobalTransform.Basis.GetRotationQuaternion();
        bool laserActive = _laser != null && _laser.Visible;

        bool rotChanged = curRot.AngleTo(_lastSentRotation) > 0.015f;
        bool stateChanged = laserActive != _lastSentLaserActive;
        bool lengthChanged = Mathf.Abs(_currentBeamLength - _lastSentBeamLength) > 0.1f;
        bool heartbeat = _heartbeatTimer >= 0.5f;

        if (rotChanged || stateChanged || lengthChanged || (heartbeat && (laserActive || rotChanged)))
        {
            _networkSyncTimer = 0f;
            _heartbeatTimer = 0f;
            _lastSentRotation = curRot;
            _lastSentLaserActive = laserActive;
            _lastSentBeamLength = _currentBeamLength;

            Rpc(nameof(RpcSyncCameraState), curRot, laserActive, _currentBeamLength);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcSyncCameraState(Quaternion rotation, bool laserActive, float beamLength)
    {
        _syncRotation = rotation;
        _syncLaserActive = laserActive;
        _syncBeamLength = beamLength;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcPlayLockOn()
    {
        _lockOnAudioPlayer?.Play();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcPlayLaserZap()
    {
        _zapAudioPlayer?.Play();
    }

    private void OnBodyEntered(Node3D body)
    {
        if (!IsServer()) return;
        if (body is PlayerController player && player.Health != null && !player.Health.IsDead)
        {
            if (!_trackedPlayers.Contains(player))
            {
                _trackedPlayers.Add(player);
            }
        }
    }

    private void OnBodyExited(Node3D body)
    {
        if (!IsServer()) return;
        if (body is PlayerController player)
        {
            _trackedPlayers.Remove(player);
            if (_currentTarget == player)
            {
                _currentTarget = null;
                _wasTargetingPlayer = false;
                _currentBeamLength = 0f;
                if (_beamAudioPlayer != null && _beamAudioPlayer.Playing) _beamAudioPlayer.Stop();
                if (EnableScanning)
                {
                    PickNewScanTarget();
                }
            }
        }
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        BodyExited -= OnBodyExited;
        if (_beamAudioPlayer != null && _beamAudioPlayer.Playing)
        {
            _beamAudioPlayer.Stop();
        }
    }

    #region Procedural Laser Audio Synthesis

    private void InitializeAudio()
    {
        _beamAudioPlayer = new AudioStreamPlayer3D
        {
            Name = "LaserBeamAudio",
            UnitSize = 10.0f,
            MaxDistance = 35.0f,
            VolumeDb = -4.0f,
            Bus = "SFX"
        };
        _beamAudioPlayer.Stream = GenerateLaserBeamLoopWav();
        AddChild(_beamAudioPlayer);

        _lockOnAudioPlayer = new AudioStreamPlayer3D
        {
            Name = "LockOnAudio",
            UnitSize = 12.0f,
            MaxDistance = 38.0f,
            VolumeDb = -1.0f,
            Bus = "SFX"
        };
        _lockOnAudioPlayer.Stream = GenerateLockOnWav();
        AddChild(_lockOnAudioPlayer);

        _zapAudioPlayer = new AudioStreamPlayer3D
        {
            Name = "LaserZapAudio",
            UnitSize = 14.0f,
            MaxDistance = 38.0f,
            VolumeDb = 2.0f,
            Bus = "SFX"
        };
        _zapAudioPlayer.Stream = GenerateLaserZapWav();
        AddChild(_zapAudioPlayer);
    }

    private static AudioStreamWav GenerateLaserBeamLoopWav()
    {
        const int sampleRate = 44100;
        const float duration = 1.0f;
        int sampleCount = (int)(sampleRate * duration);
        byte[] data = new byte[sampleCount * 2];
        var rng = new RandomNumberGenerator();

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;

            // 120Hz power supply hum
            float bassHum = Mathf.Sin(t * Mathf.Tau * 120.0f) * 0.35f;

            // High frequency carrier tone modulated between 840Hz and 920Hz
            float modFreq = 880.0f + Mathf.Sin(t * Mathf.Tau * 8.0f) * 40.0f;
            float carrierTone = Mathf.Sin(t * Mathf.Tau * modFreq) * 0.40f;

            // Sharp harmonic overtone
            float harmonic = Mathf.Sin(t * Mathf.Tau * modFreq * 2.0f) * 0.15f;

            // Sizzling electric plasma noise
            float sizzleNoise = rng.RandfRange(-0.12f, 0.12f);

            // Subtle 60Hz buzz pulse
            float buzzGate = Mathf.Sin(t * Mathf.Tau * 60.0f) > 0.0f ? 1.0f : 0.6f;

            float sample = Mathf.Clamp((bassHum + (carrierTone + harmonic) * buzzGate + sizzleNoise), -1.0f, 1.0f);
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

    private static AudioStreamWav GenerateLockOnWav()
    {
        const int sampleRate = 44100;
        const float duration = 0.22f;
        int sampleCount = (int)(sampleRate * duration);
        byte[] data = new byte[sampleCount * 2];

        // Two rapid high-pitched electronic targeting chirps: PIP-PIP!
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float sample = 0f;

            if (t < 0.09f)
            {
                float decay = Mathf.Exp(-t * 22.0f);
                sample = Mathf.Sin(t * Mathf.Tau * 1950.0f) * decay * 0.7f;
            }
            else if (t >= 0.11f && t < 0.20f)
            {
                float t2 = t - 0.11f;
                float decay = Mathf.Exp(-t2 * 22.0f);
                sample = Mathf.Sin(t2 * Mathf.Tau * 2650.0f) * decay * 0.8f;
            }

            short val = (short)(Mathf.Clamp(sample, -1.0f, 1.0f) * 32767f);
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

    private static AudioStreamWav GenerateLaserZapWav()
    {
        const int sampleRate = 44100;
        const float duration = 0.32f;
        int sampleCount = (int)(sampleRate * duration);
        byte[] data = new byte[sampleCount * 2];
        var rng = new RandomNumberGenerator();

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleRate;
            float decay = Mathf.Exp(-t * 12.0f);

            // Downward pitch laser zap sweep: 3400Hz down to 350Hz
            float sweepFreq = Mathf.Lerp(3400.0f, 350.0f, Mathf.Pow(t / duration, 0.4f));
            float zapChirp = Mathf.Sin(t * Mathf.Tau * sweepFreq) * 0.55f;

            // Harsh electric discharge noise burst
            float crackle = rng.RandfRange(-0.35f, 0.35f) * Mathf.Exp(-t * 18.0f);

            // Punchy bass impact thump
            float bassPunch = Mathf.Sin(t * Mathf.Tau * 85.0f) * 0.45f * Mathf.Exp(-t * 16.0f);

            float sample = Mathf.Clamp((zapChirp + crackle + bassPunch) * decay, -1.0f, 1.0f);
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

    #endregion
}