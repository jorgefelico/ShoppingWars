using Godot;
using System;
using System.Collections.Generic;

public partial class ShopperBot : CharacterBody3D, IDamageable
{
    public enum BotState
    {
        Roam,
        Scavenge,
        Engage,
        Stunned
    }

    [Export] public string BotName { get; set; } = "Bot Shopper";
    [Export] public float WalkSpeed = 4.2f;
    [Export] public float RunSpeed = 6.8f;
    [Export] public float DetectionRange = 18.0f;
    [Export] public float AttackRange = 15.0f;
    [Export] public float ThrowCooldown = 3.2f;

    public Health Health { get; private set; }
    public BotState CurrentState { get; private set; } = BotState.Roam;

    private NavigationAgent3D _navAgent;
    private Node3D _characterModel;
    private AnimationTree _animTree;
    private Label3D _nameLabel;
    private Node3D _itemHand;
    private Product _heldProduct;
    private PlayerController _targetPlayer;

    private float _stateTimer = 0f;
    private float _throwTimer = 0f;
    private float _windupTimer = 0f;
    private bool _isWindingUp = false;
    private bool _isDestroyed = false;
    private Vector3 _lastVelocity = Vector3.Zero;

    private static readonly string[] SampleItems = new[]
    {
        "res://Prefabs/Products/SodaCan.tscn",
        "res://Prefabs/Products/Baguette.tscn",
        "res://Prefabs/Products/FryingPan.tscn",
        "res://Prefabs/Products/Apple.tscn",
        "res://Prefabs/Products/Football.tscn"
    };

    public override void _Ready()
    {
        AddToGroup("Players");
        AddToGroup("Bots");

        CollisionLayer = 2; // Player layer
        CollisionMask = 3;  // World & players

        // Create NavigationAgent3D
        _navAgent = new NavigationAgent3D
        {
            PathDesiredDistance = 0.5f,
            TargetDesiredDistance = 1.0f,
            PathMaxDistance = 3.0f,
            PathPostprocessing = NavigationPathQueryParameters3D.PathPostProcessing.Edgecentered
        };
        AddChild(_navAgent);

        // Collision shape (Capsule)
        var col = new CollisionShape3D();
        col.Shape = new CapsuleShape3D { Radius = 0.45f, Height = 1.8f };
        col.Position = new Vector3(0, 0.9f, 0);
        AddChild(col);

        // Health component
        Health = new Health { Name = "Health", MaxHealth = 200, CurrentHealth = 200 };
        AddChild(Health);
        Health.Died += OnDied;

        // Visual character model
        if (ResourceLoader.Exists("res://Prefabs/PlayerModel.tscn"))
        {
            var modelScene = GD.Load<PackedScene>("res://Prefabs/PlayerModel.tscn");
            _characterModel = modelScene.Instantiate<Node3D>();
            _characterModel.Name = "Model";
            _characterModel.Position = Vector3.Zero;
            AddChild(_characterModel);

            _animTree = _characterModel.GetNodeOrNull<AnimationTree>("AnimationTree");
            if (_animTree != null)
            {
                _animTree.Active = true;
            }
        }

        // Hand socket
        _itemHand = new Node3D { Name = "ItemHand", Position = new Vector3(0.28f, 0.95f, -0.4f) };
        AddChild(_itemHand);

        // Overhead Bot Nameplate
        _nameLabel = new Label3D
        {
            Text = $"🤖 {BotName} [AI]",
            Position = new Vector3(0, 2.15f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(0.35f, 0.85f, 1.0f),
            OutlineModulate = Colors.Black,
            OutlineSize = 6,
            FontSize = 20
        };
        AddChild(_nameLabel);

        // Equip a starter product
        EquipRandomItem();

        SetRandomDestination();
    }

    private void EquipRandomItem()
    {
        if (_itemHand == null) return;
        string path = SampleItems[GD.RandRange(0, SampleItems.Length - 1)];
        if (ResourceLoader.Exists(path))
        {
            var packed = GD.Load<PackedScene>(path);
            _heldProduct = packed.Instantiate<Product>();
            _heldProduct.Freeze = true;
            _heldProduct.CollisionLayer = 0;
            _heldProduct.CollisionMask = 0;
            _heldProduct.WasBought = true;
            _heldProduct.IsForSale = false;
            _itemHand.AddChild(_heldProduct);
            _heldProduct.Position = Vector3.Zero;
            _heldProduct.Rotation = Vector3.Zero;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_isDestroyed) return;
        float dt = (float)delta;

        if (_throwTimer > 0f) _throwTimer -= dt;

        Vector3 velocity = Velocity;
        if (!IsOnFloor())
        {
            velocity.Y -= 9.8f * dt;
        }
        else
        {
            velocity.Y = -0.5f;
        }

        switch (CurrentState)
        {
            case BotState.Roam:
            case BotState.Scavenge:
                HandleRoamState(dt, ref velocity);
                break;

            case BotState.Engage:
                HandleEngageState(dt, ref velocity);
                break;

            case BotState.Stunned:
                velocity.X = Mathf.MoveToward(velocity.X, 0f, 15.0f * dt);
                velocity.Z = Mathf.MoveToward(velocity.Z, 0f, 15.0f * dt);
                _stateTimer -= dt;
                if (_stateTimer <= 0f)
                {
                    CurrentState = BotState.Roam;
                    SetRandomDestination();
                }
                break;
        }

        Velocity = velocity;
        MoveAndSlide();

        // Update animation blend
        float horizSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        if (_animTree != null)
        {
            float targetBlend = horizSpeed > 5.0f ? 1.0f : (horizSpeed > 0.5f ? 0.5f : 0.0f);
            float cur = (float)_animTree.Get("parameters/blend_position");
            _animTree.Set("parameters/blend_position", Mathf.MoveToward(cur, targetBlend, dt * 6.0f));
        }

        _lastVelocity = Velocity;
    }

    private void HandleRoamState(float dt, ref Vector3 velocity)
    {
        // Scan for player if in Battle phase or practice mode
        FindPlayerTarget();
        if (_targetPlayer != null && GodotObject.IsInstanceValid(_targetPlayer) && !_targetPlayer.Health.IsDead)
        {
            CurrentState = BotState.Engage;
            return;
        }

        if (_navAgent.IsNavigationFinished())
        {
            _stateTimer -= dt;
            velocity.X = Mathf.MoveToward(velocity.X, 0f, 12.0f * dt);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0f, 12.0f * dt);
            if (_stateTimer <= 0f)
            {
                SetRandomDestination();
                _stateTimer = (float)GD.RandRange(3.0, 7.0);
            }
            return;
        }

        Vector3 nextPos = _navAgent.GetNextPathPosition();
        Vector3 moveDir = (nextPos - GlobalPosition);
        moveDir.Y = 0;
        if (moveDir.LengthSquared() > 0.01f)
        {
            moveDir = moveDir.Normalized();
            velocity.X = moveDir.X * WalkSpeed;
            velocity.Z = moveDir.Z * WalkSpeed;
            LookAtSmooth(nextPos, dt * 8.0f);
        }
    }

    private void HandleEngageState(float dt, ref Vector3 velocity)
    {
        if (_targetPlayer == null || !GodotObject.IsInstanceValid(_targetPlayer) || _targetPlayer.Health.IsDead)
        {
            CurrentState = BotState.Roam;
            SetRandomDestination();
            return;
        }

        float dist = GlobalPosition.DistanceTo(_targetPlayer.GlobalPosition);
        Vector3 playerPos = _targetPlayer.GlobalPosition;
        LookAtSmooth(playerPos, dt * 10.0f);

        if (_isWindingUp)
        {
            velocity.X = Mathf.MoveToward(velocity.X, 0f, 18.0f * dt);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0f, 18.0f * dt);

            _windupTimer += dt;
            if (_itemHand != null)
            {
                _itemHand.Position = new Vector3(0.35f, 1.15f, -0.15f + Mathf.Sin(_windupTimer * 20f) * 0.05f);
            }

            if (_windupTimer >= 0.65f)
            {
                _isWindingUp = false;
                _windupTimer = 0f;
                ExecuteThrowAtPlayer();
            }
            return;
        }

        // Repath towards player if too far
        if (dist > AttackRange)
        {
            _navAgent.TargetPosition = playerPos;
            Vector3 nextPos = _navAgent.GetNextPathPosition();
            Vector3 moveDir = (nextPos - GlobalPosition);
            moveDir.Y = 0;
            if (moveDir.LengthSquared() > 0.01f)
            {
                moveDir = moveDir.Normalized();
                velocity.X = moveDir.X * RunSpeed;
                velocity.Z = moveDir.Z * RunSpeed;
            }
        }
        else
        {
            // Close enough: stop and pitch product!
            velocity.X = Mathf.MoveToward(velocity.X, 0f, 14.0f * dt);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0f, 14.0f * dt);

            if (_throwTimer <= 0f && HasLineOfSightToPlayer())
            {
                _isWindingUp = true;
                _windupTimer = 0f;
            }
        }
    }

    private void ExecuteThrowAtPlayer()
    {
        if (_targetPlayer == null || !GodotObject.IsInstanceValid(_targetPlayer)) return;

        // If no product held, re-equip one
        if (_heldProduct == null || !GodotObject.IsInstanceValid(_heldProduct))
        {
            EquipRandomItem();
        }

        if (_heldProduct != null && GodotObject.IsInstanceValid(_heldProduct))
        {
            Product thrown = _heldProduct;
            _heldProduct = null;

            thrown.Reparent(GetTree().CurrentScene, true);
            thrown.GlobalPosition = _itemHand.GlobalPosition;
            thrown.Visible = true;
            thrown.Freeze = false;
            thrown.ActivatePhysicsAndSync();
            thrown.CollisionLayer = 1;
            thrown.CollisionMask = 3;
            thrown.Thrower = this;

            Vector3 aimPos = _targetPlayer.GlobalPosition + Vector3.Up * 0.85f;
            Vector3 throwDir = (aimPos - thrown.GlobalPosition).Normalized();
            float speed = 24.0f;
            thrown.LinearVelocity = throwDir * speed + Vector3.Up * 2.5f;

            FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.8f, "INCOMING!", UITheme.ActionRed, 40);

            _throwTimer = ThrowCooldown;
            if (_itemHand != null)
            {
                _itemHand.Position = new Vector3(0.28f, 0.95f, -0.4f);
            }

            // Re-equip new item after 1.5s
            GetTree().CreateTimer(1.5f).Connect(SceneTreeTimer.SignalName.Timeout, Callable.From(EquipRandomItem));
        }
    }

    private bool HasLineOfSightToPlayer()
    {
        if (_targetPlayer == null) return false;
        var space = GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(
            GlobalPosition + Vector3.Up * 1.2f,
            _targetPlayer.GlobalPosition + Vector3.Up * 1.2f,
            1 // World collision
        );
        var hit = space.IntersectRay(query);
        return hit.Count == 0;
    }

    private void FindPlayerTarget()
    {
        var players = GetTree().GetNodesInGroup("Players");
        foreach (Node p in players)
        {
            if (p is PlayerController pc && pc != (PlayerController)null && pc.Health != null && !pc.Health.IsDead)
            {
                float dist = GlobalPosition.DistanceTo(pc.GlobalPosition);
                if (dist <= DetectionRange)
                {
                    _targetPlayer = pc;
                    return;
                }
            }
        }
    }

    private void LookAtSmooth(Vector3 target, float weight)
    {
        Vector3 dir = target - GlobalPosition;
        dir.Y = 0;
        if (dir.LengthSquared() < 0.001f) return;
        float targetAngle = Mathf.Atan2(dir.X, dir.Z) + Mathf.Pi;
        float curAngle = Rotation.Y;
        Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(curAngle, targetAngle, weight), Rotation.Z);
    }

    private void SetRandomDestination()
    {
        if (_navAgent == null) return;
        Rid map = _navAgent.GetNavigationMap();
        if (!map.IsValid) return;

        for (int i = 0; i < 10; i++)
        {
            Vector3 pt = NavigationServer3D.MapGetRandomPoint(map, _navAgent.NavigationLayers, false);
            if (pt.Y >= -0.2f && pt.Y <= 0.5f)
            {
                _navAgent.TargetPosition = pt;
                return;
            }
        }
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        if (_isDestroyed || Health == null) return;

        Health.TakeDamage(amount);
        FloatingDamageNumber.Spawn(this, GlobalPosition + Vector3.Up * 1.4f, amount, amount >= 40 ? "CRIT!" : null);

        if (source is PlayerController pc)
        {
            _targetPlayer = pc;
            CurrentState = BotState.Engage;
        }

        if (Health.CurrentHealth <= 0)
        {
            OnDied();
            if (source is PlayerController killer)
            {
                float dist = (GlobalPosition - killer.GlobalPosition).Length();
                killer.RegisterKill(BotName, dist);
            }
        }
    }

    private void OnDied()
    {
        if (_isDestroyed) return;
        _isDestroyed = true;

        FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 1.2f, "K.O.!", UITheme.ActionRed, 52);

        if (_heldProduct != null && GodotObject.IsInstanceValid(_heldProduct))
        {
            _heldProduct.Reparent(GetTree().CurrentScene, true);
            _heldProduct.Freeze = false;
            _heldProduct.ActivatePhysicsAndSync();
            _heldProduct.CollisionLayer = 1;
            _heldProduct.CollisionMask = 3;
            _heldProduct.CanBePickedUp = true;
            _heldProduct.LinearVelocity = Vector3.Up * 3.0f + new Vector3((float)GD.RandRange(-1.5, 1.5), 0, (float)GD.RandRange(-1.5, 1.5));
        }

        // Dissolve/QueueFree after 1.5s
        var tween = CreateTween();
        tween.TweenProperty(this, "scale", Vector3.Zero, 0.45f)
             .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree));
    }
}
