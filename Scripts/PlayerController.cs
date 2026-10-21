using Godot;
using System;
using System.Collections.Generic;

public partial class PlayerController : CharacterBody3D, IDamageable
{
    private static PlayerController _instance;
    public static PlayerController Instance
    {
        get => GodotObject.IsInstanceValid(_instance) ? _instance : null;
        private set => _instance = value;
    }
    [Export] public Node3D Head { get; private set; }
    [Export] public Camera3D Camera { get; private set; }
    [Export] private RayCast3D RayCast;
    [Export] private Node3D ItemHand;
    [Export] public Inventory Inventory;
    [Export] private InventoryBar InventoryBar;
    [Export] private CanvasLayer CrossHair;
    [Export] private HealthBar HealthBar;
    [Export] public Health Health;
    [Export] private CanvasLayer DeathOverlay;
    [Export] public DamageOverlay DamageOverlay;
    [Export] private Label3D NameCard;
    [Export] public SpotLight3D Flashlight;
    [Export] public MeshInstance3D MeshInstance;
    [Export] public Node3D CharacterModel;
    [Export] public AnimationTree AnimTree;
    [Export] public float PickUpRange = 2.75f;
    [Export] private float ThrowVelocity = 26.0f;
    [Export] private float ThrowCooldown = 0.65f;
    [Export] private float MeleeCooldown = 0.55f;
    [Export] private float MeleeRange = 2.4f;
    private float _meleeCooldownTimer = 0f;
    private bool _wasRmbPressed = false;
    private bool _wasKey6Pressed = false;
    [Export] float WalkSpeed = 5.0f;
    [Export] float RunMultiplier = 1.5f;
    public float SpeedModifier { get; set; } = 1.0f;
    public float GravityModifier { get; set; } = 1.0f;
    public float JumpModifier { get; set; } = 1.0f;
    public float FrictionModifier { get; set; } = 1.0f;
    public static float GlobalDamageMultiplier { get; set; } = 1.0f;
    [Export] int StartingMoney = 175;
    public int Money { get; private set; }
    public PlayerPerk CurrentPerk { get; private set; } = PlayerPerk.None;
    [Export] public Vector3 SyncPosition = Vector3.Zero;
    [Export] public Vector3 SyncHeadRotation = Vector3.Zero;
    [Export] public Vector3 SyncCameraRotation = Vector3.Zero;
    [Export] public float TraumaDecay = 2.5f;
    [Export] public Vector3 MaxShakeTranslation = new Vector3(0.07f, 0.07f, 0.03f);
    [Export] public Vector3 MaxShakeRotation = new Vector3(Mathf.DegToRad(3.5f), Mathf.DegToRad(2.0f), Mathf.DegToRad(5.5f));
    private string _playerName = "";
    [Export]
    public string PlayerName
    {
        get => string.IsNullOrEmpty(_playerName) ? $"Player {Name}" : _playerName;
        set
        {
            _playerName = value;
            UpdateNameCardWithPerk();
        }
    }

    public int MatchKills { get; set; } = 0;
    public bool IsBountyTarget { get; private set; } = false;
    private Node3D _bountyMarker;
    private Label3D _bountyLabel;

    const float Accel = 30.0f;
    const float Friction = 25.0f;
    const float JumpVelocity = 4.5f;
    const float Sensitivity = 0.002f;
    const float Gravity = 9.8f;
    static readonly float MaxPitch = Mathf.DegToRad(85f);
    private float _cameraPitch = 0f;
    private Vector3 _cameraBasePosition = new Vector3(0f, 0.7f, 0f);
    private float _cameraTrauma = 0f;
    private Vector3 _currentShakeOffset = Vector3.Zero;
    private Vector3 _currentShakeRotation = Vector3.Zero;
    private FastNoiseLite _shakeNoise;
    private float _shakeTime = 0f;
    public bool IsRunning { get; private set; } = false;
    [Export] public CollisionShape3D PlayerCollider { get; private set; }
    public bool IsSliding { get; private set; } = false;
    public bool IsCrouching { get; private set; } = false;
    private float _slideTimer = 0f;
    private const float MaxSlideDuration = 0.85f;
    private Vector3 _slideDirection = Vector3.Zero;
    private float _slideSpeed = 0f;
    private float _slipTimer = 0f;
    private Vector3 _slipVelocity = Vector3.Zero;
    private float _slideCameraRoll = 0f;
    public Product HeldItem { get; private set; }
    private float _throwCooldownTimer = 0f;
    public float ThrowCooldownRemaining => _throwCooldownTimer;
    private float _potatoFireCooldownTimer = 0f;
    private Tween _potatoRecoilTween;
    private Control _potatoAmmoWidget;
    private Label _potatoAmmoCountLabel;
    private Label _potatoAmmoHintLabel;
    private PushableCart _currentPushedCart;
    public PushableCart CurrentPushedCart => _currentPushedCart;
    IInteractable _highlightedItem;
    bool InputDisabled = false;
    public bool IsSpectating { get; private set; } = false;
    private PlayerController _currentSpectatedPlayer;
    public PlayerController CurrentSpectatedPlayer => _currentSpectatedPlayer;
    private int _spectatedIndex = 0;
    private bool _isBeingSpectated = false;
    private HitMarker _hitMarker;
    private ComicCrosshair _comicCrosshair;
    private ItemHoverBox _hoverBox;
    private PlayerAudio _playerAudio;
    private float _stepTimer = 0f;
    private bool _isLeftFoot = true;
    private bool _wasOnFloor = true;
    private float _lastVerticalVelocity = 0f;
    private float _networkSyncTimer = 0f;
    private const float NetworkSyncInterval = 0.033f; // ~30 Hz sync rate
    private Vector3 _lastSentPos = Vector3.Zero;
    private Vector3 _lastSentHeadRot = Vector3.Zero;
    private float _lastSentPitch = 0f;
    private float _heartbeatTimer = 0f;
    private float _remoteMoveTimer = 0f;
    private Ccdik3D _armIK;
    private Skeleton3D _skeleton;
    private int _headBoneIdx = -1;
    private int _neckBoneIdx = -1;
    private float _punchTimer = 0f;
    private float _throwTimer = 0f;
    private bool _isThrowing = false;
    private Tween _throwTween;
    private bool _isMeleeSwinging = false;
    private Tween _meleeTween;
    private Vector3 _defaultItemHandPosition = new Vector3(0.28f, -0.22f, -0.38f);
    private Vector3 _defaultItemHandRotation = Vector3.Zero;
    private bool _isChargingThrow = false;
    private float _throwChargeTimer = 0f;
    private const float MaxThrowChargeTime = 0.55f;

    // Procedural First-Person Viewmodel Sway & Locomotion Bobbing
    private Vector3 _currentSwayPos = Vector3.Zero;
    private Vector3 _targetSwayPos = Vector3.Zero;
    private Vector3 _currentSwayRot = Vector3.Zero;
    private Vector3 _targetSwayRot = Vector3.Zero;
    private Vector3 _bobPos = Vector3.Zero;
    private Vector3 _bobRot = Vector3.Zero;
    private float _bobTimer = 0f;
    private float _idleTimer = 0f;
    private float _landingDip = 0f;
    private bool _wasOnFloorSway = true;
    private float _prevVertVelocitySway = 0f;

    public override void _Ready()
    {
        
        AddToGroup("Players");
        if (Head == null) Head = GetNode<Node3D>("Head");
        if (Camera == null) Camera = GetNode<Camera3D>("Head/Camera");
        if (MeshInstance == null) MeshInstance = GetNodeOrNull<MeshInstance3D>("MeshInstance3D");
        if (CharacterModel == null) CharacterModel = GetNodeOrNull<Node3D>("Sketchfab_Scene");
        if (AnimTree == null) AnimTree = GetNodeOrNull<AnimationTree>("Sketchfab_Scene/AnimationTree");
        if (AnimTree != null)
        {
            AnimTree.Active = true;
            EnsureAnimationsLoop();
        }
        UpdateCharacterModelRotation();
        if (Health == null) Health = GetNodeOrNull<Health>("Health");
        if (Inventory == null) Inventory = GetNodeOrNull<Inventory>("Inventory");
        if (PlayerCollider == null) PlayerCollider = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");

        _playerAudio = GetNodeOrNull<PlayerAudio>("PlayerAudio");
        if (_playerAudio == null)
        {
            _playerAudio = new PlayerAudio { Name = "PlayerAudio" };
            AddChild(_playerAudio);
        }

        if (int.TryParse(Name, out int peerId))
        {
            SetMultiplayerAuthority(peerId);
        }

        SyncPosition = GlobalPosition;
        SyncHeadRotation = Head != null ? Head.Rotation : Vector3.Zero;
        SyncCameraRotation = Camera != null ? Camera.Rotation : Vector3.Zero;

        GD.Print($"[PlayerController] _Ready on node '{Name}' | Authority: {GetMultiplayerAuthority()} | MyUniqueId: {Multiplayer.GetUniqueId()} | IsLocalAuth: {IsMultiplayerAuthority()}");

        if (IsMultiplayerAuthority())
        {
            Instance = this;
            GetNodeOrNull<AudioListener3D>("Head/AudioListener3D")?.MakeCurrent();

            if (NameCard != null) NameCard.Visible = false;
            if (MeshInstance != null) MeshInstance.Visible = false;
            if (CharacterModel != null)
            {
                CharacterModel.Visible = true;
                ApplyLocalBoneVisibility();
            }
            if (string.IsNullOrEmpty(PlayerName))
            {
                PlayerName = SteamManager.Instance?.GetPersonaName() ?? $"Player {Name}";
            }
            bool shouldShowMouse = (GamePhaseHUD.Instance != null && GamePhaseHUD.Instance.IsAnyModalOpen)
                                 || GameManager.Instance == null
                                 || GameManager.Instance.CurrentPhase == GamePhase.Lobby;
            if (shouldShowMouse)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            else
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            if (Camera != null)
            {
                Camera.Fov = SettingsManager.Fov;
                Camera.MakeCurrent();
                GD.Print($"[PlayerController] Activated Camera for Local Authority Player '{Name}'");
            }
            Rpc(nameof(SyncPlayerName), PlayerName);

            if (DeathOverlay is SpectatorHUD specHud)
            {
                specHud.PreviousRequested += SpectatePreviousPlayer;
                specHud.NextRequested += SpectateNextPlayer;
            }

            if (CrossHair == null) CrossHair = GetNodeOrNull<CanvasLayer>("CrossHair");
            if (CrossHair != null)
            {
                var oldDot = CrossHair.GetNodeOrNull<Control>("Dot");
                if (oldDot != null) oldDot.Visible = false;

                _comicCrosshair = new ComicCrosshair();
                CrossHair.AddChild(_comicCrosshair);

                _hitMarker = new HitMarker();
                CrossHair.AddChild(_hitMarker);

                _hoverBox = new ItemHoverBox();
                CrossHair.AddChild(_hoverBox);
            }
        }
        else
        {
            if (Camera != null)
            {
                Camera.Current = false;
            }

            if (NameCard != null)
            {
                NameCard.Visible = true;
                if (!string.IsNullOrEmpty(PlayerName))
                {
                    NameCard.Text = PlayerName;
                }
            }

            if (MeshInstance != null)
            {
                MeshInstance.Visible = true;
            }
            if (CharacterModel != null)
            {
                CharacterModel.Visible = true;
            }

            // Delete UI elements on remote player clones so their UI never renders locally!
            foreach (Node child in GetChildren())
            {
                if (child is CanvasLayer canvasLayer)
                {
                    canvasLayer.QueueFree();
                }
            }
        }

        if (DamageOverlay == null) DamageOverlay = GetNodeOrNull<DamageOverlay>("DamageOverlay");

        if (Camera != null)
        {
            _cameraBasePosition = Camera.Position;
            _cameraPitch = Camera.Rotation.X;
        }

        _shakeNoise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin,
            Frequency = 0.6f,
            Seed = (int)GD.Randi()
        };

        if (Flashlight == null) Flashlight = GetNodeOrNull<SpotLight3D>("Head/Camera/Flashlight");
        if (Flashlight != null) SetFlashlight(false);
        if (Health != null)
        {
            Health.Died += OnPlayerDied;
            Health.Damaged += OnPlayerDamaged;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.GamePhaseChanged += OnGamePhaseChangedForHover;
        }

        Money = StartingMoney;

        // In-world 3D Bounty Marker
        _bountyMarker = new Node3D { Name = "BountyMarker", Visible = false };
        _bountyMarker.Position = new Vector3(0, 2.35f, 0);

        _bountyLabel = new Label3D
        {
            Text = "🎯 $50 BOUNTY 🎯",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 26,
            OutlineSize = 6,
            Modulate = new Color(1.0f, 0.85f, 0.1f),
            OutlineModulate = Colors.Black
        };
        _bountyMarker.AddChild(_bountyLabel);

        var diamond = new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.35f, 0.35f, 0.35f) },
            Position = new Vector3(0, 0.45f, 0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.85f, 0.15f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.8f, 0.1f),
                EmissionEnergyMultiplier = 1.8f
            }
        };
        _bountyMarker.AddChild(diamond);
        AddChild(_bountyMarker);

        if (ItemHand != null)
        {
            _defaultItemHandPosition = ItemHand.Position;
            _defaultItemHandRotation = ItemHand.Rotation;
        }

        if (CharacterModel != null)
        {
            _skeleton = CharacterModel.GetNodeOrNull<Skeleton3D>("Sketchfab_model/dfd00d2a81994ddba3c7881ac50aedf5_fbx/RootNode/Object_3/GeneralSkeleton");
            if (_skeleton != null)
            {
                _headBoneIdx = _skeleton.FindBone("Head");
                _neckBoneIdx = _skeleton.FindBone("Neck");
            }

            _armIK = CharacterModel.GetNodeOrNull<Ccdik3D>("Sketchfab_model/dfd00d2a81994ddba3c7881ac50aedf5_fbx/RootNode/Object_3/GeneralSkeleton/armik");
            if (_armIK != null)
            {
                if (ItemHand != null)
                {
                    _armIK.SetTargetNode(0, _armIK.GetPathTo(ItemHand));
                }
                _armIK.Influence = 0.0f;
                _armIK.Active = false;
            }

            if (IsMultiplayerAuthority())
            {
                ApplyLocalBoneVisibility();
            }
        }
    }

    public override void _ExitTree()
    {
        _throwTween?.Kill();
        _meleeTween?.Kill();

        if (_instance == this)
        {
            _instance = null;
        }

        if (GameManager.Instance != null)
        {
            GameManager.Instance.GamePhaseChanged -= OnGamePhaseChangedForHover;
        }
        _hoverBox?.HideBox();

        if (Health != null)
        {
            Health.Died -= OnPlayerDied;
            Health.Damaged -= OnPlayerDamaged;
        }
        if (DeathOverlay is SpectatorHUD specHud)
        {
            specHud.PreviousRequested -= SpectatePreviousPlayer;
            specHud.NextRequested -= SpectateNextPlayer;
        }
        if (_currentSpectatedPlayer != null && GodotObject.IsInstanceValid(_currentSpectatedPlayer))
        {
            _currentSpectatedPlayer.SetSpectateTargetActive(false);
        }
    }

    public override void _EnterTree()
    {
        if (int.TryParse(Name, out int peerId))
        {
            SetMultiplayerAuthority(peerId);
        }
    }

    public void ResetMoney()
    {
        Money = StartingMoney;
    }

    public void SetPerk(PlayerPerk perk)
    {
        CurrentPerk = perk;
        ApplyCurrentPerk();

        if (IsMultiplayerAuthority())
        {
            if (Multiplayer.HasMultiplayerPeer())
            {
                Rpc(nameof(RpcSyncPerk), (int)perk);
            }
            GamePhaseHUD.Instance?.UpdatePerkDisplay(perk);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncPerk(int perkInt)
    {
        CurrentPerk = (PlayerPerk)perkInt;
        ApplyCurrentPerk();
    }

    public void ApplyCurrentPerk()
    {
        // Tank: +60 Max Health (260 HP instead of 200 HP)
        if (Health != null)
        {
            int oldMax = Health.MaxHealth;
            Health.MaxHealth = (CurrentPerk == PlayerPerk.Tank) ? 260 : 200;
            if (GameManager.Instance?.CurrentPhase == GamePhase.Lobby || 
                GameManager.Instance?.CurrentPhase == GamePhase.ShoppingTransition || 
                GameManager.Instance?.CurrentPhase == GamePhase.Shopping ||
                GameManager.Instance?.CurrentPhase == GamePhase.RoundOver)
            {
                Health.CurrentHealth = Health.MaxHealth;
            }
            else if (Health.MaxHealth > oldMax)
            {
                Health.CurrentHealth = Mathf.Min(Health.MaxHealth, Health.CurrentHealth + (Health.MaxHealth - oldMax));
            }
        }

        // Sticky Fingers: 6 inventory slots instead of 5
        if (Inventory != null)
        {
            int targetSlots = (CurrentPerk == PlayerPerk.StickyFingers) ? 6 : 5;
            Inventory.SetInventorySize(targetSlots);
        }

        UpdateNameCardWithPerk();
        _hoverBox?.Refresh(this);
    }

    public int GetDiscountedPrice(int originalPrice)
    {
        if (CurrentPerk == PlayerPerk.BargainHunter)
        {
            return Mathf.Max(1, Mathf.RoundToInt(originalPrice * 0.75f));
        }
        return originalPrice;
    }

    public void UpdateNameCardWithPerk()
    {
        if (NameCard == null) NameCard = GetNodeOrNull<Label3D>("NameCard");
        if (NameCard != null)
        {
            string baseName = string.IsNullOrEmpty(_playerName) ? $"Player {Name}" : _playerName;
            if (PerkDatabase.Perks.TryGetValue(CurrentPerk, out var def))
            {
                NameCard.Text = $"{def.Icon} {baseName}";
            }
            else
            {
                NameCard.Text = baseName;
            }
        }
    }

    public void ResetForNewRound(Vector3 spawnPosition = default)
    {
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcResetForNewRound), spawnPosition);
        }
        else
        {
            RpcResetForNewRound(spawnPosition);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcResetForNewRound(Vector3 spawnPosition)
    {
        if (spawnPosition != Vector3.Zero)
        {
            GlobalPosition = spawnPosition;
            SyncPosition = spawnPosition;
        }
        Velocity = Vector3.Zero;

        ResetMoney();
        MatchKills = 0;
        SetBountyTarget(false);
        ApplyCurrentPerk();
        if (Health != null)
        {
            Health.ResetHealth();
        }
        
        if (Inventory != null)
        {
            Inventory.ClearInventory();
        }

        if (_currentSpectatedPlayer != null && GodotObject.IsInstanceValid(_currentSpectatedPlayer))
        {
            _currentSpectatedPlayer.SetSpectateTargetActive(false);
            _currentSpectatedPlayer = null;
        }
        
        IsSpectating = false;
        InputDisabled = false;
        _isBeingSpectated = false;
        
        if (MeshInstance != null) MeshInstance.Visible = !IsMultiplayerAuthority();
        if (CharacterModel != null) CharacterModel.Visible = true;
        if (NameCard != null && !IsMultiplayerAuthority()) NameCard.Visible = true;
        
        CollisionLayer = 2; // Layer 2: Player
        CollisionMask = 1;  // Layer 1: World
        if (GetNodeOrNull<CollisionShape3D>("CollisionShape3D") is CollisionShape3D col)
        {
            col.Disabled = false;
            col.SetDeferred("disabled", false);
        }
        
        if (IsMultiplayerAuthority())
        {
            if (MeshInstance != null) MeshInstance.Visible = false;
            if (CharacterModel != null)
            {
                CharacterModel.Visible = true;
                ApplyLocalBoneVisibility();
            }
            if (Camera != null) Camera.MakeCurrent();
            GetNodeOrNull<AudioListener3D>("Head/AudioListener3D")?.MakeCurrent();
            if (DeathOverlay != null) DeathOverlay.Visible = false;
            if (HealthBar != null) HealthBar.Visible = true;
            if (CrossHair != null) CrossHair.Visible = true;
            if (InventoryBar != null) InventoryBar.Visible = true;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _Process(double delta)
    {
        if (_bountyMarker != null && _bountyMarker.Visible)
        {
            _bountyMarker.RotateY((float)delta * 3.0f);
        }

        if (_punchTimer > 0f)
        {
            _punchTimer = Mathf.Max(0f, _punchTimer - (float)delta);
        }

        if (_throwTimer > 0f)
        {
            _throwTimer = Mathf.Max(0f, _throwTimer - (float)delta);
        }

        if (IsMultiplayerAuthority())
        {
            if (Health == null) return;

            if (Health.IsDead)
            {
                if (!IsSpectating)
                {
                    StartSpectating();
                }
                UpdateSpectatingState();
                return;
            }

            ApplyLocalBoneVisibility();
            UpdateCameraShake((float)delta);
            UpdateWeaponSwayAndBob((float)delta);

            if (_comicCrosshair != null)
            {
                var hVel = new Vector2(Velocity.X, Velocity.Z).Length();
                bool airborne = !IsOnFloor();
                bool targetingInteractable = _highlightedItem != null;
                _comicCrosshair.UpdateCrosshair(hVel, IsRunning, airborne, targetingInteractable);
            }
        }
        else
        {
            if (Health != null && Health.IsDead)
            {
                if (MeshInstance != null && MeshInstance.Visible) MeshInstance.Visible = false;
                if (CharacterModel != null && CharacterModel.Visible) CharacterModel.Visible = false;
                if (NameCard != null && NameCard.Visible) NameCard.Visible = false;
            }
            else if (!_isBeingSpectated)
            {
                if (NameCard != null)
                {
                    if (!NameCard.Visible) NameCard.Visible = true;
                    if (!string.IsNullOrEmpty(PlayerName) && NameCard.Text != PlayerName)
                    {
                        NameCard.Text = PlayerName;
                    }
                }
                if (MeshInstance != null && !MeshInstance.Visible)
                {
                    MeshInstance.Visible = true;
                }
                if (CharacterModel != null && !CharacterModel.Visible)
                {
                    CharacterModel.Visible = true;
                }
            }

            // Smooth framerate-independent network interpolation for remote player clones
            float distance = GlobalPosition.DistanceTo(SyncPosition);
            if (distance > 6.0f)
            {
                GlobalPosition = SyncPosition;
            }
            else
            {
                float lerpFactor = 1.0f - Mathf.Exp(-22.0f * (float)delta);
                GlobalPosition = GlobalPosition.Lerp(SyncPosition, lerpFactor);
            }

            // Spatial 3D footsteps for remote players
            if (distance > 0.06f && (Health == null || !Health.IsDead))
            {
                _stepTimer += (float)delta;
                bool isRunning = distance > 0.22f;
                float stepInterval = isRunning ? 0.28f : 0.42f;
                if (_stepTimer >= stepInterval)
                {
                    _stepTimer = 0f;
                    _playerAudio?.PlayFootstep(isRunning, _isLeftFoot);
                    _isLeftFoot = !_isLeftFoot;
                }
            }
            else
            {
                _stepTimer = 0.14f;
            }

            float rotLerpFactor = 1.0f - Mathf.Exp(-22.0f * (float)delta);
            if (Head != null)
            {
                Head.Rotation = new Vector3(
                    Mathf.LerpAngle(Head.Rotation.X, SyncHeadRotation.X, rotLerpFactor),
                    Mathf.LerpAngle(Head.Rotation.Y, SyncHeadRotation.Y, rotLerpFactor),
                    Mathf.LerpAngle(Head.Rotation.Z, SyncHeadRotation.Z, rotLerpFactor)
                );
            }

            if (Camera != null)
            {
                Camera.Rotation = new Vector3(
                    Mathf.LerpAngle(Camera.Rotation.X, SyncCameraRotation.X, rotLerpFactor),
                    Mathf.LerpAngle(Camera.Rotation.Y, SyncCameraRotation.Y, rotLerpFactor),
                    Mathf.LerpAngle(Camera.Rotation.Z, SyncCameraRotation.Z, rotLerpFactor)
                );
            }

            if (AnimTree != null)
            {
                if (distance > 0.05f)
                {
                    _remoteMoveTimer = 0.30f;
                }
                else
                {
                    _remoteMoveTimer = Mathf.Max(0f, _remoteMoveTimer - (float)delta);
                }

                bool isMoving = _remoteMoveTimer > 0f;
                bool isRunning = distance > 0.18f;
                float targetBlend = !isMoving ? 0.0f : (isRunning ? 1.0f : 0.5f);
                float currentBlend = (float)AnimTree.Get("parameters/blend_position");
                AnimTree.Set("parameters/blend_position", Mathf.MoveToward(currentBlend, targetBlend, (float)delta * 5.0f));
            }
        }

        UpdateCharacterModelRotation();
        UpdateArmIK((float)delta);
    }


    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsMultiplayerAuthority()) return;

        if (GameManager.Instance?.CurrentPhase == GamePhase.GameOver)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            return;
        }

        if (IsSpectating)
        {
            if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
            {
                if (mouseButton.ButtonIndex == MouseButton.Left)
                {
                    SpectateNextPlayer();
                }
                else if (mouseButton.ButtonIndex == MouseButton.Right)
                {
                    SpectatePreviousPlayer();
                }
                else if (mouseButton.ButtonIndex == MouseButton.WheelUp)
                {
                    SpectatePreviousPlayer();
                }
                else if (mouseButton.ButtonIndex == MouseButton.WheelDown)
                {
                    SpectateNextPlayer();
                }
                return;
            }

            if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
            {
                if (keyEvent.Keycode == Key.A || keyEvent.Keycode == Key.Left)
                {
                    SpectatePreviousPlayer();
                    return;
                }
                if (keyEvent.Keycode == Key.D || keyEvent.Keycode == Key.Right || keyEvent.Keycode == Key.Space)
                {
                    SpectateNextPlayer();
                    return;
                }
            }

            return;
        }

        bool isModalOpen = (GamePhaseHUD.Instance != null && GamePhaseHUD.Instance.IsAnyModalOpen)
                         || (GameManager.Instance?.CurrentPhase == GamePhase.Lobby && GamePhaseHUD.Instance != null && GamePhaseHUD.Instance.IsTutorialOpen);
        if (isModalOpen)
        {
            return;
        }

        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (InputDisabled) return;
            if (motion.Relative.Length() > 500f) return;
            Head.RotateY(-motion.Relative.X * Sensitivity * SettingsManager.MouseSensitivity);
            _cameraPitch -= motion.Relative.Y * Sensitivity * SettingsManager.MouseSensitivity;
            _cameraPitch = Mathf.Clamp(_cameraPitch, -MaxPitch, MaxPitch);
            ApplyCameraTransform();
            UpdateCharacterModelRotation();
            AddWeaponSway(motion.Relative);
        }

        if (@event is InputEventMouseButton mouseBtn && mouseBtn.Pressed)
        {
            if (isModalOpen || (GamePhaseHUD.Instance != null && GamePhaseHUD.Instance.IsAnyModalOpen))
            {
                return;
            }
            if (Input.MouseMode == Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }

        if (@event is InputEventKey key && key.Pressed && key.Keycode == Key.F && !key.Echo)
        {
            ToggleFlashlight();
        }
    }

    public static void SetGlobalFlashlight(bool enabled)
    {
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc && pc.IsMultiplayerAuthority())
                {
                    pc.SetFlashlight(enabled);
                }
            }
        }
    }

    public void ToggleFlashlight()
    {
        if (Flashlight == null) return;
        SetFlashlight(!Flashlight.Visible);
    }

    public void SetFlashlight(bool enabled)
    {
        if (Flashlight == null) return;
        Flashlight.Visible = enabled;
        if (Multiplayer.HasMultiplayerPeer() && IsMultiplayerAuthority())
        {
            Rpc(nameof(RpcSyncFlashlight), enabled);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcSyncFlashlight(bool visible)
    {
        if (Flashlight != null) Flashlight.Visible = visible;

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcSyncFlashlight), visible);
                    }
                }
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_throwCooldownTimer > 0f)
        {
            _throwCooldownTimer = Mathf.Max(0f, _throwCooldownTimer - (float)delta);
        }
        if (_meleeCooldownTimer > 0f)
        {
            _meleeCooldownTimer = Mathf.Max(0f, _meleeCooldownTimer - (float)delta);
        }
        if (_potatoFireCooldownTimer > 0f)
        {
            _potatoFireCooldownTimer = Mathf.Max(0f, _potatoFireCooldownTimer - (float)delta);
        }
        if (HeldItem is PotatoGun pgActive && pgActive.IsReloading)
        {
            UpdatePotatoAmmoHUD();
        }

        if (!IsMultiplayerAuthority()) return;
        if (InputDisabled || GameManager.Instance?.CurrentPhase == GamePhase.GameOver || (GamePhaseHUD.Instance != null && GamePhaseHUD.Instance.IsAnyModalOpen)) return;
        HandleThrow(delta);
        HandleMelee();
        HandleUseItem();
        UpdateTargeting();
        HandleInteract();
        HandleDropItem();
        HandleInventoryActions();
        HandleMovement(delta);

        SyncPosition = GlobalPosition;
        SyncHeadRotation = Head != null ? Head.Rotation : Vector3.Zero;
        SyncCameraRotation = new Vector3(_cameraPitch, 0f, 0f);

        _networkSyncTimer += (float)delta;
        _heartbeatTimer += (float)delta;

        if (_networkSyncTimer >= NetworkSyncInterval && Multiplayer.HasMultiplayerPeer())
        {
            bool posChanged = GlobalPosition.DistanceSquaredTo(_lastSentPos) > 0.0004f;
            bool headChanged = (Head != null) && Head.Rotation.DistanceSquaredTo(_lastSentHeadRot) > 0.0004f;
            bool pitchChanged = Mathf.Abs(_cameraPitch - _lastSentPitch) > 0.015f;
            bool heartbeat = _heartbeatTimer >= 0.35f;

            if (posChanged || headChanged || pitchChanged || heartbeat)
            {
                _networkSyncTimer = 0f;
                _heartbeatTimer = 0f;
                _lastSentPos = GlobalPosition;
                _lastSentHeadRot = Head != null ? Head.Rotation : Vector3.Zero;
                _lastSentPitch = _cameraPitch;

                Rpc(nameof(RpcSyncTransform), SyncPosition, SyncHeadRotation, SyncCameraRotation);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcSyncTransform(Vector3 position, Vector3 headRotation, Vector3 cameraRotation)
    {
        SyncPosition = position;
        SyncHeadRotation = headRotation;
        SyncCameraRotation = cameraRotation;

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcSyncTransform), position, headRotation, cameraRotation);
                    }
                }
            }
        }
    }

    private void UpdateTargeting()
    {
        RayCast.ForceRaycastUpdate();
        if (RayCast.GetCollider() is IInteractable interactable)
        {
            if (interactable is Product p && p == HeldItem) return;

            if (interactable != _highlightedItem)
            {
                if (_highlightedItem is GodotObject prev && GodotObject.IsInstanceValid(prev))
                {
                    _highlightedItem.OutlineOff();
                }
                _highlightedItem = interactable;
                _highlightedItem.OutlineOn();
                UpdateHoverCard();
            }
        }
        else if (_highlightedItem != null)
        {
            if (_highlightedItem is GodotObject prev && GodotObject.IsInstanceValid(prev))
            {
                _highlightedItem.OutlineOff();
            }
            _highlightedItem = null;
            _hoverBox?.HideBox();
        }
    }

    private void UpdateHoverCard()
    {
        if (_hoverBox == null) return;

        if (_highlightedItem is Product product)
        {
            _hoverBox.ShowProduct(product, this);
        }
        else if (_highlightedItem is ReadyUp readyUp)
        {
            _hoverBox.ShowReadyUp(readyUp);
        }
        else if (_highlightedItem != null)
        {
            _hoverBox.ShowGeneric(_highlightedItem.HoverText);
        }
        else
        {
            _hoverBox.HideBox();
        }
    }

    private void OnGamePhaseChangedForHover()
    {
        if (_highlightedItem != null)
        {
            UpdateHoverCard();
        }
    }

    private void HandleInteract()
    {
        if (InputDisabled) return;
        if (!Input.IsActionJustPressed("interact")) return;

        if (_currentPushedCart != null)
        {
            ReleasePushedCart(shoveImpulse: true);
            return;
        }

        if (RayCast.GetCollider() is IInteractable interactable)
        {
            interactable.Interact(this);
        }
    }

    public void OnCartGrabbed(PushableCart cart)
    {
        _currentPushedCart = cart;
    }

    public void OnCartReleased()
    {
        _currentPushedCart = null;
    }

    public void ReleasePushedCart(bool shoveImpulse = false)
    {
        if (_currentPushedCart != null && GodotObject.IsInstanceValid(_currentPushedCart))
        {
            Vector3 shove = Vector3.Zero;
            if (shoveImpulse && Head != null)
            {
                Vector3 forward = -Head.GlobalBasis.Z;
                forward.Y = 0;
                shove = forward.Normalized() * 11.5f;
            }
            var cart = _currentPushedCart;
            _currentPushedCart = null;
            cart.Release(shove);
        }
        else
        {
            _currentPushedCart = null;
        }
    }

    private void HandleDropItem()
    {
        if (InputDisabled || _isThrowing || _isMeleeSwinging) return;
        if (!Input.IsActionJustPressed("drop_item")) return;

        CancelThrowCharge();
        if (HeldItem != null)
        {
            if (GameManager.Instance?.CurrentPhase == GamePhase.Shopping) HeldItem.IsForSale = true;
            Rpc(nameof(RPCDropItem), HeldItem.GetPath());
        }
    }

    public void UpdateHandItemVisibility()
    {
        if (ItemHand == null) return;
        HeldItem = Inventory != null ? Inventory.GetItem(Inventory.selectedItemIndex) : null;
        foreach (Node child in ItemHand.GetChildren())
        {
            if (child is Product p)
            {
                p.Visible = (HeldItem != null && p == HeldItem);
            }
        }
        UpdatePotatoAmmoHUD();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RPCPickupItem(NodePath nodePath)
    {
        Product item = GetNodeOrNull<Product>(nodePath);
        if (item == null) return;

        // Parent new item to hand and disable physics
        item.CollisionLayer = 0;
        item.CollisionMask = 0;
        item.Freeze = true;
        item.DeactivatePhysicsAndSync();
        item.Reparent(ItemHand);
        item.Position = Vector3.Zero;
        item.Rotation = Vector3.Zero;
        item.Scale = Vector3.One;
        item.Visible = false;

        _playerAudio?.PlayPickupChime();

        if (IsMultiplayerAuthority())
        {
            if (_highlightedItem != null && _highlightedItem as Product == item)
            {
                _highlightedItem = null;
                _hoverBox?.HideBox();
            }
            Inventory.AddItem(item);
            UpdateHandItemVisibility();

            NodePath activePath = HeldItem != null ? HeldItem.GetPath() : new NodePath();
            Rpc(nameof(RpcSyncActiveHeldItem), activePath);
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RPCPickupItem), nodePath);
                    }
                }
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RPCDropItem(NodePath nodePath)
    {
        Product item = GetNodeOrNull<Product>(nodePath);
        if (item == null) return;
        item.Reparent(GetTree().CurrentScene);
        item.CollisionLayer = 1;
        item.CollisionMask = 3;
        item.Freeze = false;
        item.ActivatePhysicsAndSync();
        item.Visible = true;

        if (IsMultiplayerAuthority())
        {
            Inventory.RemoveItem(item);
            UpdateHandItemVisibility();

            NodePath activePath = HeldItem != null ? HeldItem.GetPath() : new NodePath();
            Rpc(nameof(RpcSyncActiveHeldItem), activePath);
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RPCDropItem), nodePath);
                    }
                }
            }
        }
    }



    public static void SetGlobalSpeedModifier(float modifier)
    {
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc)
                {
                    pc.SpeedModifier = modifier;
                }
            }
        }
    }

    public static void SetGlobalGravityModifier(float gravityMod, float jumpMod = 1.0f)
    {
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc)
                {
                    pc.GravityModifier = gravityMod;
                    pc.JumpModifier = jumpMod;
                }
            }
        }
    }

    public static void SetGlobalFrictionModifier(float modifier)
    {
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc)
                {
                    pc.FrictionModifier = modifier;
                }
            }
        }
    }

    private void HandleMovement(double delta)
    {
        if (InputDisabled)
        {
            if (AnimTree != null)
            {
                float currentBlend = (float)AnimTree.Get("parameters/blend_position");
                AnimTree.Set("parameters/blend_position", Mathf.MoveToward(currentBlend, 0.0f, (float)delta * 6.0f));
            }
            return;
        }
        if (Input.IsActionPressed("sprint"))
        {
            IsRunning = true;
        }
        else
        {
            IsRunning = false;
        }

        float effectiveGravity = Gravity * GravityModifier;
        if (IsOnFloor())
        {
            Velocity = new Vector3(Velocity.X, -effectiveGravity, Velocity.Z);
        }
        else
        {
            Velocity = new Vector3(Velocity.X, Velocity.Y - effectiveGravity * (float)delta, Velocity.Z);
        }

        if (Input.IsActionJustPressed("jump") && IsOnFloor())
        {
            if (_currentPushedCart != null)
            {
                ReleasePushedCart(shoveImpulse: true);
            }
            Velocity = new Vector3(Velocity.X, JumpVelocity * JumpModifier, Velocity.Z);
            _playerAudio?.PlayJump();
            if (IsSliding)
            {
                IsSliding = false;
                if (Multiplayer.HasMultiplayerPeer())
                {
                    Rpc(nameof(RpcSyncSlideState), false);
                }
            }
        }

        // --- Slip Handling (Banana peel / soap puddle) ---
        if (_slipTimer > 0f)
        {
            if (_currentPushedCart != null)
            {
                ReleasePushedCart(shoveImpulse: false);
            }
            _slipTimer -= (float)delta;
            Velocity = new Vector3(_slipVelocity.X, Velocity.Y, _slipVelocity.Z);
            _slipVelocity = _slipVelocity.MoveToward(Vector3.Zero, 12.0f * (float)delta);
            if (_slipTimer <= 0f)
            {
                IsSliding = false;
                _slideCameraRoll = 0f;
                if (Multiplayer.HasMultiplayerPeer())
                {
                    Rpc(nameof(RpcSyncSlideState), false);
                }
            }
        }
        else
        {
            // --- Crouch & Slide Input Handling ---
            bool crouchPressed = Input.IsActionJustPressed("crouch");
            bool crouchHeld = Input.IsActionPressed("crouch");

            // Powerslide trigger: sprinting on floor with momentum and tap crouch
            float horizSpeedSq = Velocity.X * Velocity.X + Velocity.Z * Velocity.Z;
            if (crouchPressed && IsOnFloor() && IsRunning && horizSpeedSq > 8.0f && !IsSliding)
            {
                if (_currentPushedCart != null)
                {
                    ReleasePushedCart(shoveImpulse: false);
                }
                IsSliding = true;
                _slideTimer = MaxSlideDuration;
                _slideDirection = new Vector3(Velocity.X, 0, Velocity.Z).Normalized();
                float perkSpeedMultiplier = (CurrentPerk == PlayerPerk.SpeedDemon) ? 1.20f : 1.0f;
                _slideSpeed = WalkSpeed * RunMultiplier * perkSpeedMultiplier * 1.35f;
                _playerAudio?.PlaySlide();
                _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.08f, 0f, 1f);
                if (Multiplayer.HasMultiplayerPeer())
                {
                    Rpc(nameof(RpcSyncSlideState), true);
                }
            }

            if (IsSliding)
            {
                _slideTimer -= (float)delta;
                _slideSpeed = Mathf.MoveToward(_slideSpeed, 0f, 10.5f * FrictionModifier * (float)delta);
                Velocity = new Vector3(_slideDirection.X * _slideSpeed, Velocity.Y, _slideDirection.Z * _slideSpeed);

                // Cancel slide on jumping or coming to a near stop
                if (_slideTimer <= 0f || _slideSpeed < 1.4f || !IsOnFloor())
                {
                    IsSliding = false;
                    if (Multiplayer.HasMultiplayerPeer())
                    {
                        Rpc(nameof(RpcSyncSlideState), false);
                    }
                }
            }
            else
            {
                IsCrouching = crouchHeld && IsOnFloor();
            }
        }

        Vector2 movementAxis = Input.GetVector("move_left", "move_right", "move_back", "move_forward");
        if (!IsSliding && _slipTimer <= 0f)
        {
            Vector3 direction = new Vector3(movementAxis.X, 0, -movementAxis.Y);
            Vector3 worldDir = Head.GlobalBasis * direction;
            float perkSpeedMultiplier = (CurrentPerk == PlayerPerk.SpeedDemon) ? 1.20f : 1.0f;
            float crouchMult = IsCrouching ? 0.52f : 1.0f;
            float cartSpeedMult = (_currentPushedCart != null) ? 1.25f : 1.0f;
            Vector3 target = worldDir * WalkSpeed * SpeedModifier * perkSpeedMultiplier * crouchMult * cartSpeedMult * (IsRunning ? RunMultiplier : 1);
            float newX = Mathf.MoveToward(Velocity.X, target.X, Accel * (float)delta);
            float newZ = Mathf.MoveToward(Velocity.Z, target.Z, Accel * (float)delta);
            if (movementAxis != Vector2.Zero)
            {
                Velocity = new Vector3(newX, Velocity.Y, newZ);
            }
            else
            {
                float effectiveFriction = Friction * FrictionModifier;
                newX = Mathf.MoveToward(Velocity.X, 0, effectiveFriction * (float)delta);
                newZ = Mathf.MoveToward(Velocity.Z, 0, effectiveFriction * (float)delta);
                Velocity = new Vector3(newX, Velocity.Y, newZ);
            }
        }

        MoveAndSlide();

        // Dynamic head/camera height for Powerslide and Crouch (duck under flying items)
        float targetHeadY = (IsSliding) ? 0.22f : (IsCrouching ? 0.35f : 0.70f);
        if (Head != null)
        {
            Vector3 headPos = Head.Position;
            headPos.Y = Mathf.Lerp(headPos.Y, targetHeadY, (float)delta * 14.0f);
            Head.Position = headPos;
        }

        // Adjust collider shape during crouch/slide so bullets and items fly over
        if (PlayerCollider != null)
        {
            Vector3 targetScale = (IsSliding || IsCrouching) ? new Vector3(1f, 0.52f, 1f) : Vector3.One;
            Vector3 targetPos = (IsSliding || IsCrouching) ? new Vector3(0f, -0.44f, 0f) : Vector3.Zero;
            PlayerCollider.Scale = PlayerCollider.Scale.Lerp(targetScale, (float)delta * 14.0f);
            PlayerCollider.Position = PlayerCollider.Position.Lerp(targetPos, (float)delta * 14.0f);
        }

        // Push dynamic physics bodies & Slide Tackle
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D col = GetSlideCollision(i);
            var collider = col.GetCollider();

            // Slide-kick tackle on other players or enemies
            if (IsSliding && collider is IDamageable victim && victim != (IDamageable)this)
            {
                victim.TakeDamage(18, this);
                FloatingDamageNumber.SpawnText(this, col.GetPosition() + Vector3.Up * 0.45f, "SLIDE TACKLE!", UITheme.ActionRed, 42);
                if (collider is CharacterBody3D cb)
                {
                    cb.Velocity += _slideDirection * 8.0f;
                }
            }

            if (collider is RigidBody3D rb && !rb.Freeze)
            {
                Vector3 pushDir = -col.GetNormal();
                pushDir.Y = 0;
                if (pushDir.LengthSquared() > 0.001f)
                {
                    pushDir = pushDir.Normalized();
                    float forceMult = IsSliding ? 18.0f : 2.0f;
                    float pushForce = Mathf.Clamp(Velocity.Length() * forceMult, 2.0f, 25.0f);
                    rb.ApplyImpulse(pushDir * pushForce, col.GetPosition() - rb.GlobalPosition);
                }
            }
        }

        if (AnimTree != null)
        {
            float targetBlend = 0.0f;
            if (movementAxis != Vector2.Zero || IsSliding)
            {
                targetBlend = (IsRunning || IsSliding) ? 1.0f : 0.5f;
            }
            float currentBlend = (float)AnimTree.Get("parameters/blend_position");
            float newBlend = Mathf.MoveToward(currentBlend, targetBlend, (float)delta * 6.0f);
            AnimTree.Set("parameters/blend_position", newBlend);
        }

        // Landing impact audio
        if (!_wasOnFloor && IsOnFloor())
        {
            if (_lastVerticalVelocity < -1.8f)
            {
                _playerAudio?.PlayLand(Mathf.Abs(_lastVerticalVelocity));
            }
        }
        _wasOnFloor = IsOnFloor();
        _lastVerticalVelocity = Velocity.Y;

        // Dynamic footstep audio (suppressed during powerslide)
        if (IsOnFloor() && movementAxis != Vector2.Zero && !IsSliding && _slipTimer <= 0f)
        {
            _stepTimer += (float)delta;
            float stepInterval = IsRunning ? 0.28f : (IsCrouching ? 0.55f : 0.42f);
            if (_stepTimer >= stepInterval)
            {
                _stepTimer = 0f;
                _playerAudio?.PlayFootstep(IsRunning, _isLeftFoot);
                _isLeftFoot = !_isLeftFoot;
            }
        }
        else
        {
            _stepTimer = 0.14f;
        }

        if (Camera != null && IsMultiplayerAuthority())
        {
            float targetFov = 75.0f;
            if (IsSliding)
            {
                targetFov = 88.0f;
            }
            else if (IsRunning && movementAxis != Vector2.Zero && IsOnFloor())
            {
                targetFov = 85.0f;
            }
            else if (IsCrouching)
            {
                targetFov = 70.0f;
            }
            if (SpeedModifier > 1.2f)
            {
                targetFov += 8.0f;
            }
            Camera.Fov = Mathf.Lerp(Camera.Fov, targetFov, (float)delta * 7.0f);
        }
    }

    private bool _wasUseKeyPressed = false;
    private void HandleUseItem()
    {
        bool isUseKeyPressed = Input.IsKeyPressed(Key.R);
        
        if (isUseKeyPressed && !_wasUseKeyPressed)
        {
            if (HeldItem is PotatoGun potatoGun)
            {
                if (potatoGun.TryReload(this))
                {
                    UpdatePotatoAmmoHUD();
                }
            }
            else if (HeldItem != null && HeldItem.IsConsumable && HeldItem.HealAmount > 0)
            {
                if (Health != null && Health.CurrentHealth < Health.MaxHealth)
                {
                    Health.Heal(HeldItem.HealAmount);
                    _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.1f, 0f, 1f);
                    Rpc(nameof(RpcConsumeItem), HeldItem.GetPath());
                }
            }
        }
        _wasUseKeyPressed = isUseKeyPressed;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcConsumeItem(NodePath itemPath)
    {
        Product item = GetNodeOrNull<Product>(itemPath);
        if (item == null) return;
        
        if (IsMultiplayerAuthority())
        {
            Inventory.RemoveItem(item);
            UpdateHandItemVisibility();
            NodePath activePath = HeldItem != null ? HeldItem.GetPath() : new NodePath();
            Rpc(nameof(RpcSyncActiveHeldItem), activePath);
        }
        
        item.QueueFree();
        
        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcConsumeItem), itemPath);
                    }
                }
            }
        }
    }

    private void CancelThrowCharge()
    {
        if (_isChargingThrow)
        {
            _isChargingThrow = false;
            _throwChargeTimer = 0f;
            _comicCrosshair?.SetChargeProgress(0f);
            if (ItemHand != null && !_isThrowing && !_isMeleeSwinging)
            {
                ItemHand.Position = _defaultItemHandPosition;
                ItemHand.Rotation = _defaultItemHandRotation;
            }
        }
    }

    private void HandleThrow(double delta)
    {
        if (HeldItem is PotatoGun potatoGun)
        {
            if (Input.IsActionJustPressed("fire"))
            {
                if (_throwCooldownTimer > 0f || _isThrowing || _isMeleeSwinging || _punchTimer > 0f) return;
                HandlePotatoGunFire(potatoGun);
            }
            return;
        }

        // Regular throwable item charging & throwing
        if (_isChargingThrow)
        {
            // Validation: cancel if item lost, dead, or swinging
            if (HeldItem == null || !GodotObject.IsInstanceValid(HeldItem) || (Health != null && Health.IsDead) || _isMeleeSwinging)
            {
                CancelThrowCharge();
                return;
            }

            _throwChargeTimer += (float)delta;
            float chargeRatio = Mathf.Clamp(_throwChargeTimer / MaxThrowChargeTime, 0f, 1f);

            // Reticle charge indication
            _comicCrosshair?.SetChargeProgress(chargeRatio);

            // Hand wind-up pullback animation during charging
            if (ItemHand != null && !_isThrowing)
            {
                Vector3 pullbackOffset = new Vector3(0.04f, 0.05f, 0.12f) * chargeRatio;
                Vector3 pullbackRot = new Vector3(Mathf.DegToRad(16f), Mathf.DegToRad(10f), Mathf.DegToRad(-8f)) * chargeRatio;
                Vector3 jitter = chargeRatio >= 0.85f
                    ? new Vector3((float)GD.RandRange(-0.002, 0.002), (float)GD.RandRange(-0.002, 0.002), (float)GD.RandRange(-0.002, 0.002))
                    : Vector3.Zero;

                ItemHand.Position = _defaultItemHandPosition + pullbackOffset + jitter;
                ItemHand.Rotation = _defaultItemHandRotation + pullbackRot;
            }

            // Release on button release
            if (!Input.IsActionPressed("fire"))
            {
                float finalRatio = chargeRatio;
                CancelThrowCharge();

                if (GameManager.Instance == null || GameManager.Instance.CurrentPhase == GamePhase.BattleRoyale)
                {
                    _throwCooldownTimer = ThrowCooldown;
                    float chargePower = Mathf.Lerp(1.0f, 1.50f, finalRatio);
                    float dmgMultiplier = Mathf.Lerp(1.0f, 1.35f, finalRatio);
                    bool isFastball = finalRatio >= 0.82f;
                    StartThrowSequence(chargePower, dmgMultiplier, isFastball);
                }
            }
        }
        else if (Input.IsActionJustPressed("fire") && HeldItem != null)
        {
            if (_throwCooldownTimer > 0f || _isThrowing || _isMeleeSwinging || _punchTimer > 0f) return;

            if (GameManager.Instance == null || GameManager.Instance.CurrentPhase == GamePhase.BattleRoyale)
            {
                _isChargingThrow = true;
                _throwChargeTimer = 0f;
            }
        }
    }

    private void StartThrowSequence(float chargePower = 1.0f, float dmgMultiplier = 1.0f, bool isFastball = false)
    {
        if (ItemHand == null || HeldItem == null) return;

        _isThrowing = true;
        _throwTimer = isFastball ? 0.28f : 0.35f;

        // Kill any existing throw tween
        _throwTween?.Kill();
        _throwTween = CreateTween();

        float windupDuration = isFastball ? 0.05f : 0.07f;
        float whipDuration = isFastball ? 0.045f : 0.06f;
        float followDuration = isFastball ? 0.10f : 0.12f;

        // 1. Wind-up (Cock back arm and item)
        Vector3 windupPos = _defaultItemHandPosition + new Vector3(0.04f, 0.06f, 0.10f);
        Vector3 windupRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(20f), Mathf.DegToRad(10f), Mathf.DegToRad(-8f));

        _throwTween.TweenProperty(ItemHand, "position", windupPos, windupDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _throwTween.Parallel().TweenProperty(ItemHand, "rotation", windupRot, windupDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        // 2. Forward Whip stroke
        Vector3 whipPos = _defaultItemHandPosition + new Vector3(-0.04f, -0.04f, -0.16f);
        Vector3 whipRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-24f), Mathf.DegToRad(-10f), Mathf.DegToRad(10f));

        _throwTween.TweenProperty(ItemHand, "position", whipPos, whipDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        _throwTween.Parallel().TweenProperty(ItemHand, "rotation", whipRot, whipDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);

        // 3. Apex / Release Callback
        _throwTween.TweenCallback(Callable.From(() =>
        {
            if (HeldItem == null || !GodotObject.IsInstanceValid(HeldItem) || (Health != null && Health.IsDead))
            {
                _isThrowing = false;
                return;
            }

            Vector3 camForward = -Camera.GlobalBasis.Z;
            Vector3 aimPoint = Camera.GlobalPosition + camForward * 12.0f;
            Vector3 spawnPos = ItemHand != null ? ItemHand.GlobalPosition : (Camera.GlobalPosition + (-Camera.GlobalBasis.Z * 0.5f));
            Vector3 dir = (aimPoint - spawnPos).Normalized();
            float perkThrowMultiplier = (CurrentPerk == PlayerPerk.PowerArm) ? 1.30f : 1.0f;
            float speed = ThrowVelocity * HeldItem.ThrowMultiplier * perkThrowMultiplier * chargePower;
            NodePath itemPath = HeldItem.GetPath();

            _cameraTrauma = Mathf.Clamp(_cameraTrauma + (isFastball ? 0.18f : 0.08f), 0f, 1f);
            Rpc(nameof(RpcThrowItem), itemPath, dir * speed, dmgMultiplier, isFastball);
        }));

        // 4. Follow-through & Reset
        _throwTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, followDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        _throwTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, followDuration)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        // 5. Finished callback
        _throwTween.TweenCallback(Callable.From(() =>
        {
            _isThrowing = false;
        }));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcThrowItem(NodePath itemPath, Vector3 launchVelocity, float dmgMultiplier = 1.0f, bool isFastball = false)
    {
        Product item = GetNodeOrNull<Product>(itemPath);
        if (item == null) return;

        item.Thrower = this;
        item.ResetImpact();
        item.LaunchPowerMultiplier = dmgMultiplier;
        item.IsFastball = isFastball;
        item.ActivateTrail(isFastball);

        item.Reparent(GetTree().CurrentScene);
        Vector3 spawnPos = ItemHand != null ? ItemHand.GlobalPosition : (Camera.GlobalPosition + (-Camera.GlobalBasis.Z * 0.5f));
        item.GlobalPosition = spawnPos;
        item.CollisionLayer = 1;
        item.CollisionMask = 3;
        item.Freeze = false;
        item.ActivatePhysicsAndSync();
        item.Visible = true;
        item.LinearVelocity = launchVelocity;

        if (isFastball)
        {
            _playerAudio?.PlayFastballWhoosh();
        }
        else
        {
            _playerAudio?.PlayThrowWhoosh();
        }

        // Visual throw whip on remote player model
        if (!IsMultiplayerAuthority() && ItemHand != null)
        {
            _throwTimer = 0.28f;
            _throwTween?.Kill();
            _throwTween = CreateTween();
            Vector3 whipPos = _defaultItemHandPosition + new Vector3(-0.04f, -0.04f, -0.16f);
            Vector3 whipRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-22f), Mathf.DegToRad(-12f), Mathf.DegToRad(8f));
            _throwTween.TweenProperty(ItemHand, "position", whipPos, 0.05f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _throwTween.Parallel().TweenProperty(ItemHand, "rotation", whipRot, 0.05f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _throwTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.14f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _throwTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.14f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }

        if (IsMultiplayerAuthority())
        {
            Inventory.RemoveItem(item);
            UpdateHandItemVisibility();

            NodePath activePath = HeldItem != null ? HeldItem.GetPath() : new NodePath();
            Rpc(nameof(RpcSyncActiveHeldItem), activePath);
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcThrowItem), itemPath, launchVelocity, dmgMultiplier, isFastball);
                    }
                }
            }
        }
    }

    private void HandlePotatoGunFire(PotatoGun potatoGun)
    {
        if (_potatoFireCooldownTimer > 0f || potatoGun.IsReloading) return;

        if (potatoGun.CurrentAmmo <= 0)
        {
            potatoGun.PlayEmptySound();
            ShowAmmoAlert("⚠️ NO SPUDS! Press [R] to Reload");
            potatoGun.TryReload(this);
            UpdatePotatoAmmoHUD();
            return;
        }

        _potatoFireCooldownTimer = potatoGun.FireRate;
        _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.18f, 0f, 1f);

        Vector3 camPos = Camera != null ? Camera.GlobalPosition : GlobalPosition;
        Vector3 camForward = Camera != null ? -Camera.GlobalBasis.Z : -GlobalBasis.Z;
        Vector3 aimPoint = camPos + camForward * 35.0f;

        var spaceState = GetWorld3D()?.DirectSpaceState;
        if (spaceState != null)
        {
            var rayQuery = PhysicsRayQueryParameters3D.Create(camPos, camPos + camForward * 55.0f);
            rayQuery.CollisionMask = 1 | 2; // World and Players
            rayQuery.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var rayHit = spaceState.IntersectRay(rayQuery);
            if (rayHit.Count > 0 && rayHit.ContainsKey("position"))
            {
                aimPoint = (Vector3)rayHit["position"];
            }
        }

        Vector3 muzzlePos = potatoGun.GetMuzzleGlobalPosition();
        if ((muzzlePos - camPos).Dot(camForward) < 0.3f && Camera != null)
        {
            muzzlePos = camPos + camForward * 0.75f + Camera.GlobalBasis.X * 0.22f + (-Camera.GlobalBasis.Y * 0.12f);
        }

        Vector3 launchDir = (aimPoint - muzzlePos).Normalized();
        float perkSpeedMultiplier = (CurrentPerk == PlayerPerk.PowerArm) ? 1.30f : 1.0f;
        float speed = potatoGun.ProjectileSpeed * perkSpeedMultiplier;
        Vector3 launchVelocity = launchDir * speed;
        bool isSuperSpud = potatoGun.HasSuperSpuds;

        PlayPotatoGunRecoil();

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcFirePotato), muzzlePos, launchVelocity, isSuperSpud);
        }
        else
        {
            RpcFirePotato(muzzlePos, launchVelocity, isSuperSpud);
        }

        UpdatePotatoAmmoHUD();
        InventoryBar?.Refresh(Inventory, Inventory?.selectedItemIndex ?? 0);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcFirePotato(Vector3 muzzlePos, Vector3 launchVelocity, bool isSuperSpud = false)
    {
        if (HeldItem is PotatoGun pg)
        {
            pg.OnFired(muzzlePos, launchVelocity);
        }
        else if (ItemHand != null)
        {
            foreach (Node child in ItemHand.GetChildren())
            {
                if (child is PotatoGun remotePg && remotePg.Visible)
                {
                    remotePg.OnFired(muzzlePos, launchVelocity);
                    break;
                }
            }
        }

        if (!IsMultiplayerAuthority())
        {
            PlayPotatoGunRecoil();
        }

        SpawnPotatoProjectile(muzzlePos, launchVelocity, isSuperSpud);

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcFirePotato), muzzlePos, launchVelocity, isSuperSpud);
                    }
                }
            }
        }
    }

    private void SpawnPotatoProjectile(Vector3 muzzlePos, Vector3 launchVelocity, bool isSuperSpud = false)
    {
        PackedScene projScene = GD.Load<PackedScene>("res://Prefabs/PotatoProjectile.tscn");
        if (projScene == null) return;

        PotatoProjectile proj = projScene.Instantiate<PotatoProjectile>();
        if (proj == null) return;

        proj.Shooter = this;
        proj.IsSuperSpud = isSuperSpud;

        Node targetParent = GetTree().CurrentScene?.GetNodeOrNull("SpawnedProjectiles") ?? GetTree().CurrentScene;
        if (targetParent != null)
        {
            targetParent.AddChild(proj);
            proj.GlobalPosition = muzzlePos;
            proj.LinearVelocity = launchVelocity;

            if (launchVelocity.LengthSquared() > 1.0f)
            {
                proj.LookAt(muzzlePos + launchVelocity.Normalized(), Vector3.Up);
            }

            proj.AddCollisionExceptionWith(this);
            if (HeldItem != null)
            {
                proj.AddCollisionExceptionWith(HeldItem);
            }
        }
    }

    private void PlayPotatoGunRecoil()
    {
        if (ItemHand == null) return;

        _potatoRecoilTween?.Kill();
        _potatoRecoilTween = CreateTween();

        Vector3 kickPos = _defaultItemHandPosition + new Vector3(0.01f, 0.04f, 0.12f);
        Vector3 kickRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(12f), Mathf.DegToRad(-3f), Mathf.DegToRad(2f));

        _potatoRecoilTween.TweenProperty(ItemHand, "position", kickPos, 0.04f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _potatoRecoilTween.Parallel().TweenProperty(ItemHand, "rotation", kickRot, 0.04f)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

        _potatoRecoilTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.16f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _potatoRecoilTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.16f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    public void PlayPotatoGunReloadAnim()
    {
        if (ItemHand == null) return;

        _potatoRecoilTween?.Kill();
        _potatoRecoilTween = CreateTween();

        Vector3 lowerPos = _defaultItemHandPosition + new Vector3(0.0f, -0.10f, 0.05f);
        Vector3 pumpPos = _defaultItemHandPosition + new Vector3(-0.02f, -0.06f, -0.06f);

        _potatoRecoilTween.TweenProperty(ItemHand, "position", lowerPos, 0.25f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _potatoRecoilTween.TweenProperty(ItemHand, "position", pumpPos, 0.35f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
        _potatoRecoilTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.35f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

        UpdatePotatoAmmoHUD();
    }

    public void OnPotatoGunReloadComplete()
    {
        UpdatePotatoAmmoHUD();
        InventoryBar?.Refresh(Inventory, Inventory?.selectedItemIndex ?? 0);
    }

    private void EnsurePotatoAmmoHUD()
    {
        if (_potatoAmmoWidget != null || CrossHair == null || !IsMultiplayerAuthority()) return;

        var panel = new PanelContainer
        {
            Name = "PotatoAmmoWidget",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        panel.AnchorLeft = 0.5f;
        panel.AnchorRight = 0.5f;
        panel.AnchorTop = 0.5f;
        panel.AnchorBottom = 0.5f;
        panel.OffsetLeft = -130f;
        panel.OffsetRight = 130f;
        panel.OffsetTop = 40f;
        panel.OffsetBottom = 100f;
        panel.AddThemeStyleboxOverride("panel", UITheme.CreateComicCard(
            new Color(0.08f, 0.09f, 0.14f, 0.92f),
            UITheme.FlyerYellow,
            cornerRadius: 8,
            borderWidth: 2,
            shadowOffset: 3
        ));

        _potatoAmmoWidget = panel;

        var vBox = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _potatoAmmoWidget.AddChild(vBox);

        _potatoAmmoCountLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        UITheme.FormatComicLabel(_potatoAmmoCountLabel, UITheme.TitleFont, 20, UITheme.FlyerYellow, UITheme.InkBlack, 4, UITheme.InkBlack, new Vector2I(2, 2));
        vBox.AddChild(_potatoAmmoCountLabel);

        _potatoAmmoHintLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        UITheme.FormatComicLabel(_potatoAmmoHintLabel, UITheme.BodyFont, 11, UITheme.PaperCream, UITheme.InkBlack, 3);
        vBox.AddChild(_potatoAmmoHintLabel);

        CrossHair.AddChild(_potatoAmmoWidget);
    }

    public void UpdatePotatoAmmoHUD()
    {
        if (!IsMultiplayerAuthority()) return;
        EnsurePotatoAmmoHUD();
        if (_potatoAmmoWidget == null) return;

        if (HeldItem is PotatoGun pg)
        {
            _potatoAmmoWidget.Visible = true;
            if (pg.IsReloading)
            {
                _potatoAmmoCountLabel.Text = "RELOADING...";
                _potatoAmmoCountLabel.AddThemeColorOverride("font_color", UITheme.ElectricCyan);
                _potatoAmmoHintLabel.Text = "Pumping PVC Air Chamber...";
            }
            else if (pg.CurrentAmmo <= 0)
            {
                _potatoAmmoCountLabel.Text = $"0 / {pg.MaxAmmo} SPUDS";
                _potatoAmmoCountLabel.AddThemeColorOverride("font_color", UITheme.ActionRed);
                _potatoAmmoHintLabel.Text = "PRESS [R] TO RELOAD";
            }
            else
            {
                if (pg.HasSuperSpuds)
                {
                    _potatoAmmoCountLabel.Text = $"{pg.CurrentAmmo} / {pg.MaxAmmo} SUPER SPUDS";
                    _potatoAmmoCountLabel.AddThemeColorOverride("font_color", UITheme.ClearanceOrange);
                    _potatoAmmoHintLabel.Text = "[LMB] Super Spud (+15 DMG!)  •  [RMB] Club";
                }
                else
                {
                    _potatoAmmoCountLabel.Text = $"{pg.CurrentAmmo} / {pg.MaxAmmo} SPUDS";
                    _potatoAmmoCountLabel.AddThemeColorOverride("font_color", UITheme.FlyerYellow);
                    _potatoAmmoHintLabel.Text = "[LMB] Fire Spud  •  [RMB] Club  •  [R] Pump / Reload";
                }
            }
        }
        else
        {
            _potatoAmmoWidget.Visible = false;
        }
    }

    public void ShowAmmoAlert(string message)
    {
        if (_potatoAmmoHintLabel != null)
        {
            _potatoAmmoHintLabel.Text = message;
            _potatoAmmoHintLabel.AddThemeColorOverride("font_color", new Color(1f, 0.3f, 0.3f));
        }
    }

    private void HandleMelee()
    {
        bool isAltPressed = Input.IsActionJustPressed("alt_fire") || (Input.IsMouseButtonPressed(MouseButton.Right) && !_wasRmbPressed);
        _wasRmbPressed = Input.IsMouseButtonPressed(MouseButton.Right);

        if (isAltPressed)
        {
            if (_meleeCooldownTimer > 0f || _isThrowing || _isMeleeSwinging) return;
            CancelThrowCharge();
            _meleeCooldownTimer = MeleeCooldown;

            StartMeleeSwingSequence();
        }
    }

    private void StartMeleeSwingSequence()
    {
        if (ItemHand == null) return;

        _isMeleeSwinging = true;
        _punchTimer = 0.38f;

        // Snap arm IK influence immediately so the swing/punch starts instantly
        if (_armIK != null && _armIK.Influence < 0.8f)
        {
            _armIK.Influence = 1.0f;
            _armIK.Active = true;
        }

        _meleeTween?.Kill();
        _meleeTween = CreateTween();

        bool hasItem = HeldItem != null && GodotObject.IsInstanceValid(HeldItem);

        if (hasItem)
        {
            // === WEAPON / ITEM SWING ANIMATION ===
            // 1. Wind-up (Cock back & raise weapon over right shoulder): 0.07s
            Vector3 prepPos = _defaultItemHandPosition + new Vector3(0.08f, 0.09f, 0.08f);
            Vector3 prepRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(28f), Mathf.DegToRad(35f), Mathf.DegToRad(-18f));

            _meleeTween.TweenProperty(ItemHand, "position", prepPos, 0.07f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", prepRot, 0.07f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            // 2. Power Slash (Sweep down-left across the screen): 0.07s
            Vector3 slashPos = _defaultItemHandPosition + new Vector3(-0.20f, -0.06f, -0.22f);
            Vector3 slashRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-25f), Mathf.DegToRad(-50f), Mathf.DegToRad(35f));

            _meleeTween.TweenProperty(ItemHand, "position", slashPos, 0.07f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", slashRot, 0.07f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);

            // 3. Apex Impact Check (at t = 0.14s)
            _meleeTween.TweenCallback(Callable.From(() =>
            {
                ExecuteMeleeHitCheck(true);
            }));

            // 4. Follow-Through & Recovery: 0.14s
            _meleeTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.14f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.14f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            // 5. Finished callback
            _meleeTween.TweenCallback(Callable.From(() =>
            {
                _isMeleeSwinging = false;
            }));
        }
        else
        {
            // === BARE-FIST PUNCH ANIMATION ===
            // 1. Cock Back: 0.05s
            Vector3 prepPos = _defaultItemHandPosition + new Vector3(0.04f, 0.03f, 0.08f);
            Vector3 prepRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(15f), Mathf.DegToRad(10f), 0f);

            _meleeTween.TweenProperty(ItemHand, "position", prepPos, 0.05f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", prepRot, 0.05f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            // 2. Punch Thrust (Straight cross towards crosshair with wrist roll): 0.06s
            Vector3 punchPos = _defaultItemHandPosition + new Vector3(-0.10f, 0.02f, -0.26f);
            Vector3 punchRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-15f), Mathf.DegToRad(-15f), Mathf.DegToRad(-35f));

            _meleeTween.TweenProperty(ItemHand, "position", punchPos, 0.06f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", punchRot, 0.06f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);

            // 3. Apex Impact Check (at t = 0.11s)
            _meleeTween.TweenCallback(Callable.From(() =>
            {
                ExecuteMeleeHitCheck(false);
            }));

            // 4. Retraction & Recovery: 0.13s
            _meleeTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.13f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.13f)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);

            // 5. Finished callback
            _meleeTween.TweenCallback(Callable.From(() =>
            {
                _isMeleeSwinging = false;
            }));
        }

        _playerAudio?.PlayThrowWhoosh();
    }

    private void AddWeaponSway(Vector2 mouseDelta)
    {
        if (ItemHand == null || !IsMultiplayerAuthority()) return;

        float swaySens = 0.0006f;
        _targetSwayPos.X = Mathf.Clamp(_targetSwayPos.X - mouseDelta.X * swaySens, -0.025f, 0.025f);
        _targetSwayPos.Y = Mathf.Clamp(_targetSwayPos.Y + mouseDelta.Y * swaySens, -0.020f, 0.020f);
        _targetSwayRot.Z = Mathf.Clamp(_targetSwayRot.Z + mouseDelta.X * swaySens * 0.55f, -0.045f, 0.045f);
        _targetSwayRot.X = Mathf.Clamp(_targetSwayRot.X + mouseDelta.Y * swaySens * 0.45f, -0.040f, 0.040f);
    }

    private void UpdateWeaponSwayAndBob(float delta)
    {
        if (ItemHand == null || !IsMultiplayerAuthority()) return;

        // Smoothly decay mouse sway
        _currentSwayPos = _currentSwayPos.Lerp(_targetSwayPos, delta * 12.0f);
        _currentSwayRot = _currentSwayRot.Lerp(_targetSwayRot, delta * 12.0f);
        _targetSwayPos = _targetSwayPos.Lerp(Vector3.Zero, delta * 8.5f);
        _targetSwayRot = _targetSwayRot.Lerp(Vector3.Zero, delta * 8.5f);

        // Jump & Landing compression dip
        bool onFloor = IsOnFloor();
        if (!_wasOnFloorSway && onFloor)
        {
            _landingDip = -Mathf.Clamp(Mathf.Abs(_prevVertVelocitySway) * 0.0035f, 0.008f, 0.038f);
        }
        _landingDip = Mathf.Lerp(_landingDip, 0f, delta * 9.0f);
        _wasOnFloorSway = onFloor;
        _prevVertVelocitySway = Velocity.Y;

        // Locomotion bobbing
        Vector3 horizVel = new Vector3(Velocity.X, 0, Velocity.Z);
        float speed = horizVel.Length();

        if (onFloor && speed > 0.35f)
        {
            float bobFreq = IsRunning ? 12.5f : 8.5f;
            _bobTimer += delta * bobFreq;
            float bobH = IsRunning ? 0.014f : 0.007f;
            float bobW = IsRunning ? 0.009f : 0.0045f;

            _bobPos = new Vector3(
                Mathf.Cos(_bobTimer * 0.5f) * bobW,
                Mathf.Sin(_bobTimer) * bobH + _landingDip,
                0f
            );
            _bobRot = new Vector3(
                Mathf.Sin(_bobTimer) * 0.018f,
                Mathf.Cos(_bobTimer * 0.5f) * 0.014f,
                -Mathf.Cos(_bobTimer * 0.5f) * 0.022f
            );
        }
        else
        {
            // Subtle resting breathing motion
            _idleTimer += delta * 2.2f;
            Vector3 targetIdle = new Vector3(0, Mathf.Sin(_idleTimer) * 0.002f + _landingDip, 0);
            _bobPos = _bobPos.Lerp(targetIdle, delta * 6.0f);
            _bobRot = _bobRot.Lerp(Vector3.Zero, delta * 6.0f);
        }

        // Apply procedural transforms to ItemHand when not swinging or charging throw
        if (!_isMeleeSwinging && !_isChargingThrow && !_isThrowing)
        {
            ItemHand.Position = _defaultItemHandPosition + _currentSwayPos + _bobPos;
            ItemHand.Rotation = _defaultItemHandRotation + _currentSwayRot + _bobRot;
        }
    }

    private void ExecuteMeleeHitCheck(bool hasItem)
    {
        if (Health != null && Health.IsDead) return;

        bool isBattle = GameManager.Instance == null || GameManager.Instance.CurrentPhase == GamePhase.BattleRoyale;
        int damage = 12; // Base bare-fist punch
        bool shouldBreak = false;
        Product swingItem = HeldItem;

        if (swingItem != null && GodotObject.IsInstanceValid(swingItem))
        {
            damage = Mathf.Max(15, (int)(swingItem.Damage * 0.6f));
            if (isBattle)
            {
                swingItem.CurrentDurability--;
                if (swingItem.CurrentDurability <= 0)
                {
                    shouldBreak = true;
                }
            }
        }

        if (CurrentPerk == PlayerPerk.PowerArm)
        {
            damage = (int)(damage * 1.25f);
        }

        if (!isBattle)
        {
            damage = 0;
            shouldBreak = false;
        }

        // --- Mid-Air Batting & Deflection Sweep ---
        Product bestBatTarget = null;
        float bestDist = float.MaxValue;
        Vector3 camPos = Camera != null ? Camera.GlobalPosition : GlobalPosition;
        Vector3 camForward = Camera != null ? -Camera.GlobalBasis.Z : -GlobalBasis.Z;

        var products = GetTree().GetNodesInGroup("Products");
        foreach (var node in products)
        {
            if (node is Product product && GodotObject.IsInstanceValid(product))
            {
                if (product == swingItem || product.GetParent() != GetTree().CurrentScene) continue;
                if (product.Freeze) continue;
                if (product.LinearVelocity.LengthSquared() < 9.0f) continue; // Moving fast enough to be airborne projectile

                Vector3 toProd = product.GlobalPosition - camPos;
                float dist = toProd.Length();
                if (dist > 3.2f || dist < 0.2f) continue;

                float dot = camForward.Dot(toProd.Normalized());
                if (dot > 0.35f && dist < bestDist)
                {
                    bestDist = dist;
                    bestBatTarget = product;
                }
            }
        }

        if (bestBatTarget != null)
        {
            string swingName = swingItem != null ? (swingItem.DisplayName?.ToString() ?? swingItem.Name.ToString()) : "";
            bool isBat = swingName.Contains("Bat", StringComparison.OrdinalIgnoreCase);
            bool isMetalTool = swingName.Contains("Pan", StringComparison.OrdinalIgnoreCase)
                            || swingName.Contains("Sledge", StringComparison.OrdinalIgnoreCase)
                            || swingName.Contains("Wrench", StringComparison.OrdinalIgnoreCase)
                            || swingName.Contains("Crowbar", StringComparison.OrdinalIgnoreCase);

            float speedMult = isBat ? 1.60f : (isMetalTool ? 1.50f : 1.35f);
            float minSpeed = isBat ? 36.0f : (isMetalTool ? 32.0f : 28.0f);
            float dmgBonus = isBat ? 1.50f : (isMetalTool ? 1.35f : 1.20f);

            string popupText = isBat ? "⚾ HOME RUN!" : (isMetalTool ? "💥 CLANG! DEFLECTED!" : "💥 PARRY!");
            Color popupCol = isBat ? new Color(1.0f, 0.88f, 0.2f) : (isMetalTool ? new Color(0.2f, 0.85f, 1.0f) : new Color(1.0f, 0.55f, 0.15f));

            Vector3 batDir = (camForward + Vector3.Up * 0.08f).Normalized();
            float incomingSpeed = bestBatTarget.LinearVelocity.Length();
            float newSpeed = Mathf.Max(minSpeed, incomingSpeed * speedMult);
            Vector3 newVelocity = batDir * newSpeed;

            // Apply deflection immediately on authority
            bestBatTarget.Thrower = this;
            bestBatTarget.ResetImpact();
            bestBatTarget.IsFastball = true;
            bestBatTarget.LaunchPowerMultiplier = Mathf.Max(bestBatTarget.LaunchPowerMultiplier, 1.0f) * dmgBonus;
            bestBatTarget.LinearVelocity = newVelocity;
            bestBatTarget.ActivateTrail(true);

            _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.32f, 0f, 1f);
            FloatingDamageNumber.SpawnText(this, bestBatTarget.GlobalPosition + Vector3.Up * 0.35f, popupText, popupCol, 52);
            CombatHitEffect.Spawn(this, bestBatTarget.GlobalPosition);
            _playerAudio?.PlayBatDeflect(isMetalTool || isBat, isBat);

            if (isBat && ManagerAnnouncer.Instance != null && GD.Randf() < 0.65f)
            {
                ManagerAnnouncer.Instance.AnnounceHomeRun(PlayerName);
            }
            GameManager.Instance?.RecordHomeRun(PlayerName);

            Rpc(nameof(RpcBatProjectile), bestBatTarget.GetPath(), newVelocity, isBat, isMetalTool, popupText);
        }

        // Raycast forward from camera
        var spaceState = GetWorld3D().DirectSpaceState;
        Vector3 from = Camera.GlobalPosition;
        Vector3 to = from - Camera.GlobalBasis.Z * MeleeRange;
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollisionMask = 3; // World (1) and Player (2)
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

        var result = spaceState.IntersectRay(query);
        if (result.Count > 0)
        {
            Node collider = result["collider"].As<Node>();
            Vector3 hitPos = result["position"].As<Vector3>();

            _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.2f, 0f, 1f);

            if (collider is IDamageable target && damage > 0)
            {
                bool isFatal = target is PlayerController pc && pc.Health != null && (pc.Health.CurrentHealth - damage <= 0);
                TriggerHitMarker(isFatal);

                if (Multiplayer.IsServer())
                {
                    target.TakeDamage(damage, this);
                }
                else if (Multiplayer.HasMultiplayerPeer())
                {
                    RpcId(1, nameof(RpcRequestMeleeDamage), (collider as Node3D).GetPath(), damage);
                }
            }

            CombatHitEffect.Spawn(this, hitPos);
            Rpc(nameof(RpcOnMeleeSwing), hitPos, true, hasItem);
        }
        else if (bestBatTarget == null)
        {
            _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.05f, 0f, 1f);
            Rpc(nameof(RpcOnMeleeSwing), Camera.GlobalPosition - Camera.GlobalBasis.Z * 1.5f, false, hasItem);
        }

        if (shouldBreak && swingItem != null && GodotObject.IsInstanceValid(swingItem))
        {
            Inventory?.RemoveItem(swingItem);
            UpdateHandItemVisibility();
            swingItem.QueueFree();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcBatProjectile(NodePath itemPath, Vector3 newVelocity, bool isBat, bool isMetalTool, string popupText)
    {
        Product item = GetNodeOrNull<Product>(itemPath);
        if (item == null || !GodotObject.IsInstanceValid(item)) return;

        item.Thrower = this;
        item.ResetImpact();
        item.IsFastball = true;
        item.LinearVelocity = newVelocity;
        item.ActivateTrail(true);

        Color popupCol = isBat ? new Color(1.0f, 0.88f, 0.2f) : (isMetalTool ? new Color(0.2f, 0.85f, 1.0f) : new Color(1.0f, 0.55f, 0.15f));
        FloatingDamageNumber.SpawnText(this, item.GlobalPosition + Vector3.Up * 0.35f, popupText, popupCol, 52);
        CombatHitEffect.Spawn(this, item.GlobalPosition);
        _playerAudio?.PlayBatDeflect(isMetalTool || isBat, isBat);

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcBatProjectile), itemPath, newVelocity, isBat, isMetalTool, popupText);
                    }
                }
            }
        }
    }

    private void PlayRemoteMeleeAnimation(bool hasItem)
    {
        if (ItemHand == null) return;

        _punchTimer = 0.35f;
        if (_armIK != null && _armIK.Influence < 0.8f)
        {
            _armIK.Influence = 1.0f;
            _armIK.Active = true;
        }

        _meleeTween?.Kill();
        _meleeTween = CreateTween();

        _playerAudio?.PlayThrowWhoosh();

        if (hasItem)
        {
            Vector3 slashPos = _defaultItemHandPosition + new Vector3(-0.20f, -0.06f, -0.22f);
            Vector3 slashRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-25f), Mathf.DegToRad(-50f), Mathf.DegToRad(35f));

            _meleeTween.TweenProperty(ItemHand, "position", slashPos, 0.08f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", slashRot, 0.08f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);

            _meleeTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.16f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.16f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
        else
        {
            Vector3 punchPos = _defaultItemHandPosition + new Vector3(-0.10f, 0.02f, -0.26f);
            Vector3 punchRot = _defaultItemHandRotation + new Vector3(Mathf.DegToRad(-15f), Mathf.DegToRad(-15f), Mathf.DegToRad(-35f));

            _meleeTween.TweenProperty(ItemHand, "position", punchPos, 0.07f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", punchRot, 0.07f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);

            _meleeTween.TweenProperty(ItemHand, "position", _defaultItemHandPosition, 0.14f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _meleeTween.Parallel().TweenProperty(ItemHand, "rotation", _defaultItemHandRotation, 0.14f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcRequestMeleeDamage(NodePath targetPath, int damage)
    {
        if (!Multiplayer.IsServer()) return;
        Node target = GetNodeOrNull(targetPath);
        if (target is IDamageable damageable)
        {
            damageable.TakeDamage(damage, this);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcOnMeleeSwing(Vector3 hitPos, bool didHit, bool hasItem)
    {
        if (IsMultiplayerAuthority())
        {
            if (didHit)
            {
                _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.15f, 0f, 1f);
            }
        }
        else
        {
            PlayRemoteMeleeAnimation(hasItem);
            if (didHit)
            {
                CombatHitEffect.Spawn(this, hitPos);
            }
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcOnMeleeSwing), hitPos, didHit, hasItem);
                    }
                }
            }
        }
    }

    public void TriggerHitMarker(bool isKill = false)
    {
        if (!IsMultiplayerAuthority()) return;
        _hitMarker?.Flash(isKill);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcConfirmHit(int damage, bool isFatal)
    {
        if (!IsMultiplayerAuthority()) return;
        TriggerHitMarker(isFatal);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcOnDamagedFromSource(int amount, Vector3 sourcePos)
    {
        if (!IsMultiplayerAuthority()) return;
        TriggerCameraShake(amount);
        TriggerDamageFlash(amount);
        DamageOverlay?.AddDirectionalHit(sourcePos);
    }

    private void HandleInventoryActions()
    {
        if (Input.IsActionJustPressed("slot1"))
        {
            SwitchInventorySlot(0);
        }
        if (Input.IsActionJustPressed("slot2"))
        {
            SwitchInventorySlot(1);
        }
        if (Input.IsActionJustPressed("slot3"))
        {
            SwitchInventorySlot(2);
        }
        if (Input.IsActionJustPressed("slot4"))
        {
            SwitchInventorySlot(3);
        }
        if (Input.IsActionJustPressed("slot5"))
        {
            SwitchInventorySlot(4);
        }
        if ((Input.IsActionJustPressed("slot6") || (Input.IsKeyPressed(Key.Key6) && !_wasKey6Pressed)) && Inventory.InventorySize >= 6)
        {
            SwitchInventorySlot(5);
        }
        _wasKey6Pressed = Input.IsKeyPressed(Key.Key6);
        if (Input.IsActionJustPressed("scroll_up"))
        {
            SwitchInventorySlot(Inventory.SelectNextItem());
        }
        if (Input.IsActionJustPressed("scroll_down"))
        {
            SwitchInventorySlot(Inventory.SelectPreviousItem());
        }
    }

    private void SwitchInventorySlot(int index)
    {
        if (Inventory == null || _isThrowing || _isMeleeSwinging) return;
        CancelThrowCharge();
        int prevSlot = Inventory.selectedItemIndex;
        Inventory.SetCurrentSelectedItem(index);
        if (prevSlot != Inventory.selectedItemIndex)
        {
            _playerAudio?.PlayItemSwitch();
        }
        UpdateHandItemVisibility();

        NodePath activeItemPath = HeldItem != null ? HeldItem.GetPath() : new NodePath();
        Rpc(nameof(RpcSyncActiveHeldItem), activeItemPath);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcSyncActiveHeldItem(NodePath activeItemPath)
    {
        if (ItemHand == null) return;
        foreach (Node child in ItemHand.GetChildren())
        {
            if (child is Product p)
            {
                p.Visible = !activeItemPath.IsEmpty && p.GetPath() == activeItemPath;
            }
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcSyncActiveHeldItem), activeItemPath);
                    }
                }
            }
        }
    }

    public bool TryDeductMoney(int amount)
    {
        if (Money < amount) return false;
        Money -= amount;
        GameManager.Instance?.RecordCashSpent(PlayerName, amount);
        GD.Print($"[Store] Purchased item for ${amount}. Money remaining: ${Money}");
        return true;
    }

    public void AddMoney(int amount)
    {
        Money += amount;
        GD.Print($"[Store] Earned ${amount}! Total money: ${Money}");
    }

    public void ApplyKnockback(Vector3 impulse)
    {
        Velocity += impulse;
        _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.65f, 0f, 1f);

        if (int.TryParse(Name, out int peerId) && Multiplayer.HasMultiplayerPeer())
        {
            RpcId(peerId, nameof(RpcApplyKnockback), impulse);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcApplyKnockback(Vector3 impulse)
    {
        if (IsMultiplayerAuthority())
        {
            Velocity += impulse;
            _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.65f, 0f, 1f);
        }
    }

    public Product KnockDropItem()
    {
        Product dropped = Inventory?.DropSingleItem();
        UpdateHandItemVisibility();
        return dropped;
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        if (!Multiplayer.IsServer())
        {
            if (Multiplayer.HasMultiplayerPeer())
            {
                RpcId(1, nameof(RpcRequestDamage), amount, source != null ? source.GetPath() : new NodePath());
            }
            return;
        }

        if (Health == null) Health = GetNodeOrNull<Health>("Health");
        if (Health != null)
        {
            bool wasDead = Health.IsDead;
            Health.TakeDamage(amount);

            Vector3 sourcePos = source != null ? source.GlobalPosition : (GlobalPosition - GlobalTransform.Basis.Z * 2.0f);
            if (int.TryParse(Name, out int targetPeerId))
            {
                if (Multiplayer.HasMultiplayerPeer())
                {
                    RpcId(targetPeerId, nameof(RpcOnDamagedFromSource), amount, sourcePos);
                }
                else
                {
                    RpcOnDamagedFromSource(amount, sourcePos);
                }
            }
            else
            {
                RpcOnDamagedFromSource(amount, sourcePos);
            }

            if (!wasDead && Health.IsDead)
            {
                // Fatal elimination! Reward the killer if it was another player
                if (source is PlayerController killer && killer != this && GodotObject.IsInstanceValid(killer))
                {
                    killer.OnEliminatedEnemy(this);
                }
            }
        }
    }

    public void OnEliminatedEnemy(PlayerController victim)
    {
        if (!Multiplayer.IsServer()) return;

        MatchKills++;

        if (victim != null)
        {
            float dist = (victim.GlobalPosition - GlobalPosition).Length();
            GameManager.Instance?.RecordKillDistance(PlayerName, dist);
        }

        // Reward the killer: Heal 35 HP, bonus $50 cash, and 4s speed boost!
        Health?.Heal(35);
        AddMoney(50);
        SpeedModifier = 1.35f;

        GetTree().CreateTimer(4.0).Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(this))
            {
                SpeedModifier = 1.0f;
            }
        };

        // Check if victim was the active bounty target
        if (victim != null && victim.IsBountyTarget)
        {
            GameManager.Instance?.OnBountyClaimed(this, victim);
        }
        else
        {
            GameManager.Instance?.CheckAndAssignBounty(this);
        }

        string killerName = PlayerName;
        string victimName = victim != null ? victim.PlayerName : "Shopper";

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncElimination), killerName, victimName);
        }
        else
        {
            RpcSyncElimination(killerName, victimName);
        }
    }

    public void RegisterKill(string victimName = "Opponent", float distance = 0f)
    {
        MatchKills++;
        if (distance > 0f)
        {
            GameManager.Instance?.RecordKillDistance(PlayerName, distance);
        }
        Health?.Heal(35);
        AddMoney(50);
        SpeedModifier = 1.35f;
        TriggerHitMarker(true);
        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.5f, $"+$50 REWARD! K.O. {victimName}", UITheme.FreshGreen, 44);

        GetTree().CreateTimer(4.0).Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(this))
            {
                SpeedModifier = 1.0f;
            }
        };
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcSetBounty(bool active, int bountyAmount = 50)
    {
        SetBountyTarget(active, bountyAmount);
    }

    public void SetBountyTarget(bool active, int bountyAmount = 50)
    {
        IsBountyTarget = active;
        if (_bountyMarker != null)
        {
            _bountyMarker.Visible = active;
            if (_bountyLabel != null)
            {
                _bountyLabel.Text = $"🎯 ${bountyAmount} BOUNTY 🎯";
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncElimination(string killerName, string victimName)
    {
        GD.Print($"[Elimination] {killerName} eliminated {victimName}!");
        GamePhaseHUD.Instance?.ShowEliminationNotification(killerName, victimName);
        ManagerAnnouncer.Instance?.AnnounceElimination(killerName, victimName);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcRequestDamage(int amount, NodePath sourcePath)
    {
        if (!Multiplayer.IsServer()) return;
        Node3D source = !sourcePath.IsEmpty ? GetNodeOrNull<Node3D>(sourcePath) : null;
        TakeDamage(amount, source);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void SyncPlayerName(string name)
    {
        PlayerName = name;
        if (NameCard != null)
        {
            NameCard.Text = name;
        }

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(SyncPlayerName), name);
                    }
                }
            }
        }
    }

    public void SetSpectateTargetActive(bool isBeingSpectated)
    {
        _isBeingSpectated = isBeingSpectated;
        bool shouldBeVisible = !isBeingSpectated && (Health == null || !Health.IsDead);
        if (MeshInstance != null)
        {
            MeshInstance.Visible = shouldBeVisible;
        }
        if (CharacterModel != null)
        {
            CharacterModel.Visible = shouldBeVisible;
        }
        if (NameCard != null)
        {
            NameCard.Visible = shouldBeVisible;
        }
    }

    public List<PlayerController> GetLivingPlayers()
    {
        var list = new List<PlayerController>();
        foreach (Node node in GetTree().GetNodesInGroup("Players"))
        {
            if (node is PlayerController pc && GodotObject.IsInstanceValid(pc) && pc.IsInsideTree() && pc != this)
            {
                Health health = pc.Health ?? pc.GetNodeOrNull<Health>("Health");
                if (health != null && !health.IsDead && health.CurrentHealth > 0)
                {
                    list.Add(pc);
                }
            }
        }
        return list;
    }

    public void StartSpectating()
    {
        IsSpectating = true;
        InputDisabled = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;

        _highlightedItem?.OutlineOff();
        _highlightedItem = null;
        _hoverBox?.HideBox();

        if (CrossHair != null) CrossHair.Visible = false;
        if (InventoryBar != null) InventoryBar.Visible = false;
        if (HealthBar != null) HealthBar.Visible = false;
        if (DeathOverlay != null) DeathOverlay.Visible = true;
        SetFlashlight(false);

        CollisionLayer = 0;
        CollisionMask = 0;
        GetNodeOrNull<CollisionShape3D>("CollisionShape3D")?.SetDeferred("disabled", true);
        if (MeshInstance != null) MeshInstance.Visible = false;
        if (CharacterModel != null) CharacterModel.Visible = false;
        if (NameCard != null) NameCard.Visible = false;

        var livingPlayers = GetLivingPlayers();
        if (livingPlayers.Count > 0)
        {
            _spectatedIndex = 0;
            SpectatePlayer(livingPlayers[_spectatedIndex]);
        }
        else
        {
            SpectatePlayer(null);
        }
    }

    public void SpectatePlayer(PlayerController target)
    {
        if (_currentSpectatedPlayer != null && GodotObject.IsInstanceValid(_currentSpectatedPlayer))
        {
            _currentSpectatedPlayer.SetSpectateTargetActive(false);
        }

        _currentSpectatedPlayer = target;
        var specHud = DeathOverlay as SpectatorHUD;

        if (_currentSpectatedPlayer != null && GodotObject.IsInstanceValid(_currentSpectatedPlayer))
        {
            _currentSpectatedPlayer.SetSpectateTargetActive(true);
            _currentSpectatedPlayer.Camera?.MakeCurrent();
            _currentSpectatedPlayer.GetNodeOrNull<AudioListener3D>("Head/AudioListener3D")?.MakeCurrent();
            specHud?.SetSpectating(_currentSpectatedPlayer.PlayerName);
        }
        else
        {
            if (Camera != null)
            {
                Camera.MakeCurrent();
            }
            GetNodeOrNull<AudioListener3D>("Head/AudioListener3D")?.MakeCurrent();
            specHud?.SetNoLivingPlayers();
        }
    }

    public void SpectateNextPlayer()
    {
        if (!IsSpectating) return;
        var livingPlayers = GetLivingPlayers();
        if (livingPlayers.Count == 0)
        {
            SpectatePlayer(null);
            return;
        }

        _spectatedIndex = (_spectatedIndex + 1) % livingPlayers.Count;
        SpectatePlayer(livingPlayers[_spectatedIndex]);
    }

    public void SpectatePreviousPlayer()
    {
        if (!IsSpectating) return;
        var livingPlayers = GetLivingPlayers();
        if (livingPlayers.Count == 0)
        {
            SpectatePlayer(null);
            return;
        }

        _spectatedIndex = (_spectatedIndex - 1 + livingPlayers.Count) % livingPlayers.Count;
        SpectatePlayer(livingPlayers[_spectatedIndex]);
    }

    private void UpdateSpectatingState()
    {
        if (_currentSpectatedPlayer != null)
        {
            if (!GodotObject.IsInstanceValid(_currentSpectatedPlayer) ||
                !_currentSpectatedPlayer.IsInsideTree() ||
                _currentSpectatedPlayer.Health == null ||
                _currentSpectatedPlayer.Health.IsDead)
            {
                var livingPlayers = GetLivingPlayers();
                if (livingPlayers.Count > 0)
                {
                    _spectatedIndex = _spectatedIndex % livingPlayers.Count;
                    SpectatePlayer(livingPlayers[_spectatedIndex]);
                }
                else
                {
                    SpectatePlayer(null);
                }
            }
        }
        else
        {
            var livingPlayers = GetLivingPlayers();
            if (livingPlayers.Count > 0)
            {
                _spectatedIndex = 0;
                SpectatePlayer(livingPlayers[0]);
            }
        }
    }

    private void OnPlayerDamaged(int damage)
    {
        if (!IsMultiplayerAuthority()) return;

        TriggerCameraShake(damage);
        TriggerDamageFlash(damage);
    }

    public void TriggerCameraShake(float damage = 20.0f)
    {
        if (!IsMultiplayerAuthority()) return;
        // Scale trauma: 10 dmg -> ~0.42, 30 dmg -> ~0.75, 45+ dmg -> 1.0
        float addedTrauma = Mathf.Clamp(0.25f + (damage / 45.0f) * 0.75f, 0.3f, 1.0f);
        _cameraTrauma = Mathf.Clamp(_cameraTrauma + addedTrauma, 0.0f, 1.0f);
    }

    public void TriggerDamageFlash(float damage = 20.0f)
    {
        if (!IsMultiplayerAuthority()) return;
        DamageOverlay?.Flash(damage);
    }

    private void UpdateCameraShake(float delta)
    {
        if (_cameraTrauma > 0.0f)
        {
            _cameraTrauma = Mathf.Max(0.0f, _cameraTrauma - TraumaDecay * delta);
            _shakeTime += delta * 60.0f;

            float shake = _cameraTrauma * _cameraTrauma;

            float noiseX = _shakeNoise.GetNoise2D(_shakeTime, 0.0f);
            float noiseY = _shakeNoise.GetNoise2D(0.0f, _shakeTime);
            float noiseZ = _shakeNoise.GetNoise2D(_shakeTime, 25.0f);
            float noisePitch = _shakeNoise.GetNoise2D(50.0f, _shakeTime);
            float noiseYaw = _shakeNoise.GetNoise2D(75.0f, _shakeTime);
            float noiseRoll = _shakeNoise.GetNoise2D(_shakeTime, 100.0f);

            _currentShakeOffset = new Vector3(
                noiseX * MaxShakeTranslation.X,
                noiseY * MaxShakeTranslation.Y,
                noiseZ * MaxShakeTranslation.Z
            ) * shake;

            _currentShakeRotation = new Vector3(
                noisePitch * MaxShakeRotation.X,
                noiseYaw * MaxShakeRotation.Y,
                noiseRoll * MaxShakeRotation.Z
            ) * shake;

            ApplyCameraTransform();
        }
        else if (_currentShakeOffset != Vector3.Zero || _currentShakeRotation != Vector3.Zero)
        {
            _currentShakeOffset = Vector3.Zero;
            _currentShakeRotation = Vector3.Zero;
            ApplyCameraTransform();
        }
    }

    private void ApplyCameraTransform()
    {
        if (Camera == null) return;
        Camera.Position = _cameraBasePosition + _currentShakeOffset;
        Camera.Rotation = new Vector3(_cameraPitch + _currentShakeRotation.X, _currentShakeRotation.Y, _currentShakeRotation.Z);
    }

    private void OnPlayerDied()
    {
        if (_currentPushedCart != null)
        {
            ReleasePushedCart(shoveImpulse: false);
        }
        CollisionLayer = 0;
        CollisionMask = 0;
        GetNodeOrNull<CollisionShape3D>("CollisionShape3D")?.SetDeferred("disabled", true);
        if (MeshInstance != null) MeshInstance.Visible = false;
        if (CharacterModel != null) CharacterModel.Visible = false;
        if (NameCard != null) NameCard.Visible = false;

        _cameraTrauma = 0f;
        _currentShakeOffset = Vector3.Zero;
        _currentShakeRotation = Vector3.Zero;
        ApplyCameraTransform();

        _isThrowing = false;
        _throwTween?.Kill();
        _isMeleeSwinging = false;
        _meleeTween?.Kill();
        if (ItemHand != null)
        {
            ItemHand.Position = _defaultItemHandPosition;
            ItemHand.Rotation = _defaultItemHandRotation;
        }

        if (IsMultiplayerAuthority())
        {
            StartSpectating();
        }

        DropAllHeldItems();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcDropLoot()
    {
        DropAllHeldItems();

        if (Multiplayer.IsServer())
        {
            long senderId = Multiplayer.GetRemoteSenderId();
            if (senderId != 0 && senderId != 1)
            {
                foreach (long peerId in Multiplayer.GetPeers())
                {
                    if (peerId != senderId)
                    {
                        RpcId(peerId, nameof(RpcDropLoot));
                    }
                }
            }
        }
    }

    public void DropAllHeldItems()
    {
        if (ItemHand != null)
        {
            var children = new Godot.Collections.Array<Node>(ItemHand.GetChildren());
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i] is Product product && GodotObject.IsInstanceValid(product))
                {
                    product.Reparent(GetTree().CurrentScene, true);
                    product.GlobalPosition = GlobalPosition + new Vector3(0, 0.5f, 0);
                    product.Freeze = false;
                    product.ActivatePhysicsAndSync();
                    product.CollisionLayer = 1;
                    product.CollisionMask = 3;
                    product.Visible = true;
                    product.IsForSale = false;
                    product.WasBought = true;
                    product.CanBePickedUp = true;

                    float angle = (float)(i * (2.0 * Mathf.Pi / Mathf.Max(1, children.Count)));
                    Vector3 scatterDir = new Vector3(Mathf.Cos(angle), 1.0f, Mathf.Sin(angle)).Normalized();
                    product.LinearVelocity = scatterDir * 2.5f;
                }
            }
        }

        if (Inventory != null)
        {
            Inventory.DropLoot();
        }
        HeldItem = null;
    }

    private void UpdateCharacterModelRotation()
    {
        if (CharacterModel == null || Head == null) return;
        // Align character model yaw to Head look direction (with 180 deg / Pi offset since model faces backwards by default)
        CharacterModel.Rotation = new Vector3(0f, Head.Rotation.Y + Mathf.Pi, 0f);
    }

    private void ApplyLocalBoneVisibility()
    {
        if (!IsMultiplayerAuthority() || _skeleton == null) return;
        if (_headBoneIdx < 0) _headBoneIdx = _skeleton.FindBone("Head");
        if (_neckBoneIdx < 0) _neckBoneIdx = _skeleton.FindBone("Neck");
        if (_headBoneIdx >= 0) _skeleton.SetBonePoseScale(_headBoneIdx, Vector3.Zero);
        if (_neckBoneIdx >= 0) _skeleton.SetBonePoseScale(_neckBoneIdx, Vector3.Zero);
    }

    private bool HasVisibleHeldItem()
    {
        if (IsMultiplayerAuthority())
        {
            return HeldItem != null && GodotObject.IsInstanceValid(HeldItem) && HeldItem.Visible;
        }

        if (ItemHand == null) return false;
        foreach (Node child in ItemHand.GetChildren())
        {
            if (child is Product p && p.Visible) return true;
        }
        return false;
    }

    private void UpdateArmIK(float delta)
    {
        if (_armIK == null) return;

        bool isDead = Health != null && Health.IsDead;
        bool isHolding = !isDead && (HasVisibleHeldItem() || _punchTimer > 0f || _throwTimer > 0f || _isThrowing || _isMeleeSwinging);
        float targetInfluence = isHolding ? 1.0f : 0.0f;

        // Fast blend when attacking so the punch/swing starts instantly; smooth blend when relaxing
        float blendSpeed = (_punchTimer > 0f || _throwTimer > 0f || _isThrowing || _isMeleeSwinging) ? 25.0f : 6.5f;

        // Smoothly blend influence between 0.0 (dropped arm) and 1.0 (holding item / punching / throwing)
        float currentInfluence = (float)_armIK.Influence;
        float newInfluence = Mathf.MoveToward(currentInfluence, targetInfluence, delta * blendSpeed);
        _armIK.Influence = newInfluence;
        _armIK.Active = newInfluence > 0.001f;
    }

    private void EnsureAnimationsLoop()
    {
        if (AnimTree == null) return;
        var animPlayer = AnimTree.GetNodeOrNull<AnimationPlayer>(AnimTree.AnimPlayer);
        if (animPlayer == null && CharacterModel != null)
        {
            animPlayer = CharacterModel.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        }
        if (animPlayer != null)
        {
            foreach (StringName libName in animPlayer.GetAnimationLibraryList())
            {
                var lib = animPlayer.GetAnimationLibrary(libName);
                if (lib == null) continue;
                foreach (StringName animName in lib.GetAnimationList())
                {
                    var anim = lib.GetAnimation(animName);
                    if (anim != null)
                    {
                        anim.LoopMode = Animation.LoopModeEnum.Linear;
                    }
                }
            }
        }
    }

    public void TriggerFloorSlip(Vector3 slipDir)
    {
        if (_slipTimer > 0f) return;
        _slipTimer = 1.15f;
        IsSliding = true;
        _slipVelocity = slipDir.Normalized() * WalkSpeed * RunMultiplier * 1.45f;
        _playerAudio?.PlaySlip();
        _cameraTrauma = Mathf.Clamp(_cameraTrauma + 0.35f, 0f, 1f);
        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.1f, "WHOOPS! SLIPPED!", UITheme.FlyerYellow, 44);
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncSlideState), true);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcSyncSlideState(bool sliding)
    {
        IsSliding = sliding;
    }
}
