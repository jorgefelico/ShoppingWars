using Godot;
using System;
using System.Collections.Generic;

public partial class WarehouseDoors : Node3D, IDamageable
{
    [ExportGroup("Door Mechanics")]
    [Export] public float DoorWidth = 1.72f;
    [Export] public float DoorHeight = 2.85f;
    [Export] public float SpringStiffness = 38.0f;
    [Export] public float SpringDamping = 6.8f;
    [Export] public float MaxSwingAngleDeg = 100.0f;
    [Export] public float PushOpenSpeed = 12.0f; // Responsive opening speed (rad/s)
    [Export] public bool DoubleDoors = true;

    [ExportGroup("Node References")]
    [Export] public NodePath LeftPivotPath = "LeftPivot";
    [Export] public NodePath RightPivotPath = "RightPivot";
    [Export] public NodePath LeftDoorBodyPath = "LeftPivot/DoorLeft";
    [Export] public NodePath RightDoorBodyPath = "RightPivot/DoorRight";
    [Export] public NodePath PushTriggerPath = "PushTrigger";
    [Export] public NodePath AudioPlayerPath = "AudioPlayer";

    private Node3D _leftPivot;
    private Node3D _rightPivot;
    private AnimatableBody3D _leftDoorBody;
    private AnimatableBody3D _rightDoorBody;
    private CollisionShape3D _leftDoorCol;
    private CollisionShape3D _rightDoorCol;
    private Area3D _pushTrigger;
    private AudioStreamPlayer3D _audioPlayer;

    private float _angleLeft = 0.0f;
    private float _velocityLeft = 0.0f;
    private float _angleRight = 0.0f;
    private float _velocityRight = 0.0f;

    private readonly HashSet<Node3D> _overlappingBodies = new();
    private float _lastSwingAudioTime = -10.0f;
    private float _lastBumperAudioTime = -10.0f;
    private bool _hasPlayedOpenAudio = false;
    private bool _wasMoving = false;
    private bool _isPassable = false;

    private AudioStreamWav _swingSfx;
    private AudioStreamWav _bumperSfx;
    private AudioStreamWav _impactSfx;

    public override void _Ready()
    {
        _leftPivot = GetNodeOrNull<Node3D>(LeftPivotPath);
        _rightPivot = GetNodeOrNull<Node3D>(RightPivotPath);
        _leftDoorBody = GetNodeOrNull<AnimatableBody3D>(LeftDoorBodyPath);
        _rightDoorBody = GetNodeOrNull<AnimatableBody3D>(RightDoorBodyPath);

        if (_leftDoorBody != null)
        {
            _leftDoorBody.SyncToPhysics = false;
            _leftDoorCol = _leftDoorBody.GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        }

        if (_rightDoorBody != null)
        {
            _rightDoorBody.SyncToPhysics = false;
            _rightDoorCol = _rightDoorBody.GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        }

        _pushTrigger = GetNodeOrNull<Area3D>(PushTriggerPath);
        _audioPlayer = GetNodeOrNull<AudioStreamPlayer3D>(AudioPlayerPath);

        if (_pushTrigger != null)
        {
            _pushTrigger.BodyEntered += OnPushTriggerBodyEntered;
            _pushTrigger.BodyExited += OnPushTriggerBodyExited;
        }

        // Initialize procedural audio effects
        _swingSfx = GenerateSwingSound();
        _bumperSfx = GenerateBumperSound();
        _impactSfx = GenerateImpactSound();
    }

    private void OnPushTriggerBodyEntered(Node3D body)
    {
        // Ignore door's own leaves or static geometry immediately
        if (body == null) return;
        if (body == _leftDoorBody || body == _rightDoorBody || body is WarehouseDoorLeaf) return;
        if (body is not CharacterBody3D && body is not RigidBody3D) return;

        if (!_overlappingBodies.Contains(body))
        {
            _overlappingBodies.Add(body);
        }
    }

    private void OnPushTriggerBodyExited(Node3D body)
    {
        if (body != null)
        {
            _overlappingBodies.Remove(body);
        }
    }

    private void SetDoorsPassable(bool passable)
    {
        if (_isPassable == passable) return;
        _isPassable = passable;

        // When someone is pushing through the doorway, disable physical collision
        // so the player/hazard can walk through without getting snagged or blocked.
        if (_leftDoorCol != null) _leftDoorCol.Disabled = passable;
        if (_rightDoorCol != null) _rightDoorCol.Disabled = passable;

        if (_leftDoorBody != null) _leftDoorBody.CollisionLayer = passable ? 0u : 1u;
        if (_rightDoorBody != null) _rightDoorBody.CollisionLayer = passable ? 0u : 1u;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        float maxRad = Mathf.DegToRad(MaxSwingAngleDeg);

        // Clean up any destroyed bodies
        _overlappingBodies.RemoveWhere(b => !GodotObject.IsInstanceValid(b) || !b.IsInsideTree());

        bool hasPusher = false;
        float targetAngleLeft = 0.0f;
        float targetAngleRight = 0.0f;

        if (_overlappingBodies.Count > 0)
        {
            foreach (Node3D body in _overlappingBodies)
            {
                // Strict check: only CharacterBody3D or moving RigidBody3D can be pushers!
                if (body == _leftDoorBody || body == _rightDoorBody || body is WarehouseDoorLeaf) continue;

                Vector3 localPos = ToLocal(body.GlobalPosition);
                if (localPos.Y < -0.3f || localPos.Y > DoorHeight + 0.6f) continue;
                if (Mathf.Abs(localPos.Z) > 1.6f) continue;

                float pushSign = 0.0f;
                bool isPushing = false;

                if (body is CharacterBody3D cb)
                {
                    Vector3 localVel = ToLocal(cb.GlobalPosition + cb.Velocity) - localPos;

                    bool isMovingIntoWarehouse = localPos.Z > 0.15f && localVel.Z < -0.2f;
                    bool isMovingIntoStore = localPos.Z < -0.15f && localVel.Z > 0.2f;
                    bool isInThreshold = Mathf.Abs(localPos.Z) <= 0.45f;

                    if (isMovingIntoWarehouse)
                    {
                        pushSign = 1.0f;
                        isPushing = true;
                    }
                    else if (isMovingIntoStore)
                    {
                        pushSign = -1.0f;
                        isPushing = true;
                    }
                    else if (isInThreshold)
                    {
                        // Inside the threshold: keep opening in current movement direction
                        pushSign = localVel.Z < -0.05f ? 1.0f : (localVel.Z > 0.05f ? -1.0f : (_angleLeft >= 0.0f ? 1.0f : -1.0f));
                        isPushing = true;
                    }
                }
                else if (body is RigidBody3D rb)
                {
                    // Thrown weapons / fast-moving items only
                    if (rb.LinearVelocity.Length() > 2.0f)
                    {
                        Vector3 localVel = ToLocal(rb.GlobalPosition + rb.LinearVelocity) - localPos;
                        if (Mathf.Abs(localVel.Z) > 0.8f)
                        {
                            pushSign = localVel.Z < 0.0f ? 1.0f : -1.0f;
                            isPushing = true;
                        }
                    }
                }

                if (!isPushing) continue;

                bool affectsLeft = localPos.X < 0.55f;
                bool affectsRight = localPos.X > -0.55f || !DoubleDoors;

                float desiredAngle = pushSign * Mathf.DegToRad(86.0f);

                if (affectsLeft)
                {
                    targetAngleLeft = desiredAngle;
                    hasPusher = true;
                }

                if (affectsRight && DoubleDoors)
                {
                    targetAngleRight = -desiredAngle;
                    hasPusher = true;
                }
            }
        }

        // 1. If an active pusher is moving through, actively drive doors open
        if (hasPusher)
        {
            SetDoorsPassable(true);

            // Play open swoosh sound EXACTLY ONCE when opening starts
            if (!_hasPlayedOpenAudio)
            {
                PlaySwingSfx();
                _hasPlayedOpenAudio = true;
                _wasMoving = true;
            }

            if (_leftPivot != null && targetAngleLeft != 0.0f)
            {
                float prevAngle = _angleLeft;
                _angleLeft = Mathf.MoveToward(_angleLeft, targetAngleLeft, PushOpenSpeed * dt);
                _velocityLeft = dt > 0.0f ? (_angleLeft - prevAngle) / dt : 0.0f;
            }

            if (_rightPivot != null && DoubleDoors && targetAngleRight != 0.0f)
            {
                float prevAngle = _angleRight;
                _angleRight = Mathf.MoveToward(_angleRight, targetAngleRight, PushOpenSpeed * dt);
                _velocityRight = dt > 0.0f ? (_angleRight - prevAngle) / dt : 0.0f;
            }
        }
        else
        {
            // Reset open audio trigger so next push plays cleanly once
            _hasPlayedOpenAudio = false;

            // 2. No active pusher: Spring-Damper Harmonic Oscillation back to resting center (0 degrees)
            if (_leftPivot != null)
            {
                float springTorqueL = -(SpringStiffness * _angleLeft) - (SpringDamping * _velocityLeft);
                _velocityLeft += springTorqueL * dt;
                _angleLeft += _velocityLeft * dt;

                // Max angle clamp & bumper bounce
                if (Mathf.Abs(_angleLeft) > maxRad)
                {
                    _angleLeft = Mathf.Sign(_angleLeft) * maxRad;
                    if (Mathf.Abs(_velocityLeft) > 3.0f) PlayBumperSfx();
                    _velocityLeft = -_velocityLeft * 0.22f;
                }
            }

            if (_rightPivot != null && DoubleDoors)
            {
                float springTorqueR = -(SpringStiffness * _angleRight) - (SpringDamping * _velocityRight);
                _velocityRight += springTorqueR * dt;
                _angleRight += _velocityRight * dt;

                // Max angle clamp & bumper bounce
                if (Mathf.Abs(_angleRight) > maxRad)
                {
                    _angleRight = Mathf.Sign(_angleRight) * maxRad;
                    if (Mathf.Abs(_velocityRight) > 3.0f) PlayBumperSfx();
                    _velocityRight = -_velocityRight * 0.22f;
                }
            }

            // Restore solid collision once the doorway is clear and doors are settling
            if (_isPassable && Mathf.Abs(_angleLeft) < 0.12f && Mathf.Abs(_angleRight) < 0.12f)
            {
                SetDoorsPassable(false);
            }
        }

        // Apply visual rotation to pivots
        if (_leftPivot != null) _leftPivot.Rotation = new Vector3(0, _angleLeft, 0);
        if (_rightPivot != null) _rightPivot.Rotation = new Vector3(0, _angleRight, 0);

        // 3. Audio & Settle snapping (only when released / nobody standing in doorway)
        if (!hasPusher)
        {
            float maxSpeed = Mathf.Max(Mathf.Abs(_velocityLeft), Mathf.Abs(_velocityRight));
            float maxDisp = Mathf.Max(Mathf.Abs(_angleLeft), Mathf.Abs(_angleRight));

            // Final settle snap
            if (_wasMoving && maxDisp < 0.015f && maxSpeed < 0.08f)
            {
                _angleLeft = 0.0f;
                _velocityLeft = 0.0f;
                _angleRight = 0.0f;
                _velocityRight = 0.0f;

                if (_leftPivot != null) _leftPivot.Rotation = Vector3.Zero;
                if (_rightPivot != null) _rightPivot.Rotation = Vector3.Zero;

                _wasMoving = false;
                SetDoorsPassable(false);
                PlayBumperSfx(0.6f);
            }
        }
    }

    /// <summary>
    /// Applies combat or projectile impact impulse to the door leaves.
    /// </summary>
    public void OnLeafDamaged(bool isLeft, int amount, Node3D source = null)
    {
        float pushSign = 1.0f; // Default into warehouse (-Z)
        if (source != null && GodotObject.IsInstanceValid(source))
        {
            Vector3 localSource = ToLocal(source.GlobalPosition);
            pushSign = localSource.Z >= 0.0f ? 1.0f : -1.0f;
        }

        float impulse = Mathf.Clamp(amount * 0.28f, 5.0f, 22.0f);

        if (isLeft || !DoubleDoors)
        {
            _velocityLeft += pushSign * impulse;
        }

        if (!isLeft || !DoubleDoors)
        {
            _velocityRight += -pushSign * impulse;
        }

        _wasMoving = true;
        PlayImpactSfx();
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        OnLeafDamaged(true, amount, source);
        if (DoubleDoors)
        {
            OnLeafDamaged(false, amount, source);
        }
    }

    private void PlaySwingSfx()
    {
        float now = (float)Time.GetTicksMsec() / 1000.0f;
        if (now - _lastSwingAudioTime < 0.55f || _audioPlayer == null || _swingSfx == null) return;
        _lastSwingAudioTime = now;

        _audioPlayer.Stream = _swingSfx;
        _audioPlayer.PitchScale = (float)GD.RandRange(0.92, 1.08);
        _audioPlayer.VolumeDb = -4.0f;
        _audioPlayer.Play();
    }

    private void PlayBumperSfx(float volumeFactor = 1.0f)
    {
        float now = (float)Time.GetTicksMsec() / 1000.0f;
        if (now - _lastBumperAudioTime < 0.25f || _audioPlayer == null || _bumperSfx == null) return;
        _lastBumperAudioTime = now;

        _audioPlayer.Stream = _bumperSfx;
        _audioPlayer.PitchScale = (float)GD.RandRange(0.95, 1.05);
        _audioPlayer.VolumeDb = -6.0f + Mathf.LinearToDb(Mathf.Clamp(volumeFactor, 0.1f, 1.0f));
        _audioPlayer.Play();
    }

    private void PlayImpactSfx()
    {
        if (_audioPlayer == null || _impactSfx == null) return;
        _audioPlayer.Stream = _impactSfx;
        _audioPlayer.PitchScale = (float)GD.RandRange(0.88, 1.12);
        _audioPlayer.VolumeDb = -2.0f;
        _audioPlayer.Play();
    }

    #region Procedural Audio Generators
    private static AudioStreamWav GenerateSwingSound()
    {
        int sampleRate = 22050;
        float duration = 0.35f;
        int numSamples = (int)(sampleRate * duration);
        byte[] data = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float progress = t / duration;
            float env = Mathf.Sin(progress * Mathf.Pi);

            float lowWhoosh = Mathf.Sin(t * Mathf.Tau * (130.0f - progress * 40.0f)) * env;
            float creak = Mathf.Sin(t * Mathf.Tau * 420.0f) * Mathf.Pow(env, 2.0f) * 0.25f;
            float noise = (float)GD.RandRange(-0.15, 0.15) * env;

            float sample = (lowWhoosh * 0.65f + creak + noise * 0.35f) * 0.85f;
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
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

    private static AudioStreamWav GenerateBumperSound()
    {
        int sampleRate = 22050;
        float duration = 0.18f;
        int numSamples = (int)(sampleRate * duration);
        byte[] data = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float progress = t / duration;
            float env = Mathf.Pow(1.0f - progress, 3.0f);

            float thud = Mathf.Sin(t * Mathf.Tau * (95.0f - progress * 30.0f)) * env;
            float click = (progress < 0.1f) ? Mathf.Sin(t * Mathf.Tau * 1200.0f) * (1.0f - progress / 0.1f) * 0.4f : 0.0f;
            float noise = (float)GD.RandRange(-0.12, 0.12) * env;

            float sample = (thud * 0.7f + click + noise * 0.3f);
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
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

    private static AudioStreamWav GenerateImpactSound()
    {
        int sampleRate = 22050;
        float duration = 0.28f;
        int numSamples = (int)(sampleRate * duration);
        byte[] data = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float progress = t / duration;
            float env = Mathf.Pow(1.0f - progress, 2.2f);

            float lowImpact = Mathf.Sin(t * Mathf.Tau * (110.0f - progress * 40.0f)) * env;
            float metallicClang = Mathf.Sin(t * Mathf.Tau * 680.0f) * Mathf.Pow(1.0f - progress, 5.0f) * 0.45f;
            float noise = (float)GD.RandRange(-0.25, 0.25) * env;

            float sample = (lowImpact * 0.6f + metallicClang + noise * 0.4f);
            short pcm = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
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
    #endregion
}
