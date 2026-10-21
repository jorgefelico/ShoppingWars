using Godot;
using System;

public partial class BananaPeel : Area3D
{
    private static PackedScene _bananaModel;
    private bool _triggered = false;
    private float _lifetime = 35.0f;

    public override void _Ready()
    {
        CollisionLayer = 0;
        CollisionMask = 2; // Player layer
        Monitoring = true;
        Monitorable = false;

        var col = new CollisionShape3D();
        var shape = new CylinderShape3D { Radius = 0.85f, Height = 0.4f };
        col.Shape = shape;
        col.Position = new Vector3(0, 0.2f, 0);
        AddChild(col);

        // Load visual banana model flat on ground
        if (_bananaModel == null && ResourceLoader.Exists("res://Prefabs/Products/Banana.tscn"))
        {
            _bananaModel = GD.Load<PackedScene>("res://Prefabs/Products/Banana.tscn");
        }

        if (_bananaModel != null)
        {
            var model = _bananaModel.Instantiate<Node3D>();
            model.Rotation = new Vector3(Mathf.DegToRad(90f), (float)GD.RandRange(0, Mathf.Tau), 0f);
            model.Position = new Vector3(0f, 0.05f, 0f);
            model.Scale = Vector3.One * 1.25f;
            AddChild(model);
        }

        // Yellow warning glow pulse
        var light = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.85f, 0.15f),
            LightEnergy = 0.8f,
            OmniRange = 1.8f,
            Position = new Vector3(0f, 0.15f, 0f)
        };
        AddChild(light);

        BodyEntered += OnBodyEntered;
    }

    public override void _Process(double delta)
    {
        _lifetime -= (float)delta;
        if (_lifetime <= 0f)
        {
            QueueFree();
            return;
        }

        // Also check Groombas in range
        if (!_triggered)
        {
            CheckGroombaOverlap();
        }
    }

    private void CheckGroombaOverlap()
    {
        var groombas = GetTree().GetNodesInGroup("Groombas");
        foreach (Node n in groombas)
        {
            if (n is Node3D node3D && node3D.GlobalPosition.DistanceTo(GlobalPosition) < 0.95f)
            {
                TriggerSlip(node3D);
                break;
            }
        }
    }

    private void OnBodyEntered(Node body)
    {
        if (_triggered) return;
        TriggerSlip(body);
    }

    private void TriggerSlip(Node target)
    {
        if (_triggered) return;
        _triggered = true;

        if (target is PlayerController player)
        {
            Vector3 slipDir = player.Velocity.LengthSquared() > 0.1f 
                ? player.Velocity.Normalized() 
                : -player.GlobalBasis.Z;
            player.TriggerFloorSlip(slipDir);
        }
        else if (target is Groomba groomba)
        {
            // Spin out Groomba!
            FloatingDamageNumber.SpawnText(this, GlobalPosition + Vector3.Up * 0.8f, "SPIN OUT! @ _ @", UITheme.FlyerYellow, 40);
            var tween = groomba.CreateTween();
            tween.TweenProperty(groomba, "rotation:y", groomba.Rotation.Y + Mathf.Tau * 2.0f, 0.8f)
                 .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        // Spawn comic yellow stars / puff
        SpawnSlipPuff(GlobalPosition + Vector3.Up * 0.2f);
        QueueFree();
    }

    private void SpawnSlipPuff(Vector3 pos)
    {
        var root = new Node3D { Name = "SlipPuff" };
        GetTree().CurrentScene?.AddChild(root);
        root.GlobalPosition = pos;

        var particles = new CpuParticles3D
        {
            Emitting = true,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 16,
            Lifetime = 0.6f,
            Direction = Vector3.Up,
            Spread = 85.0f,
            InitialVelocityMin = 2.0f,
            InitialVelocityMax = 4.5f,
            Gravity = new Vector3(0, -6.0f, 0)
        };

        var starMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.9f, 0.2f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.85f, 0.2f),
            EmissionEnergyMultiplier = 2.0f
        };
        var boxMesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.08f), Material = starMat };
        particles.Mesh = boxMesh;
        root.AddChild(particles);

        root.GetTree().CreateTimer(0.8f).Connect(SceneTreeTimer.SignalName.Timeout, Callable.From(root.QueueFree));
    }

    public static BananaPeel Spawn(Node context, Vector3 pos)
    {
        if (context == null || !GodotObject.IsInstanceValid(context)) return null;
        Node parent = context.GetTree()?.CurrentScene ?? context;
        if (parent == null) return null;

        var peel = new BananaPeel { Name = "BananaPeel" };
        parent.AddChild(peel);
        peel.GlobalPosition = pos;
        return peel;
    }
}
