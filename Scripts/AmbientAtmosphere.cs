using Godot;
using System;

public partial class AmbientAtmosphere : Node3D
{
    private static AmbientAtmosphere _instance;
    public static AmbientAtmosphere Instance
    {
        get => GodotObject.IsInstanceValid(_instance) ? _instance : null;
        private set => _instance = value;
    }

    [Export] public GpuParticles3D DustMotes;
    [Export] public GpuParticles3D CeilingSprinklers;
    [Export] public GpuParticles3D SprinklerMist;

    [Export] public Vector3 StoreBoundsMin = new Vector3(-88f, 0.5f, -68f);
    [Export] public Vector3 StoreBoundsMax = new Vector3(88f, 13f, 68f);
    [Export] public bool EnableDustMotes = true;

    private StandardMaterial3D _dustMaterial;
    private Color _baseMoteColor = new Color(1.0f, 0.95f, 0.85f, 0.35f);
    private Tween _colorTween;
    private bool _sprinklersActive = false;

    public override void _Ready()
    {
        Instance = this;

        if (DustMotes == null)
            DustMotes = GetNodeOrNull<GpuParticles3D>("DustMotes");
        if (CeilingSprinklers == null)
            CeilingSprinklers = GetNodeOrNull<GpuParticles3D>("CeilingSprinklers");
        if (SprinklerMist == null)
            SprinklerMist = GetNodeOrNull<GpuParticles3D>("SprinklerMist");

        if (DustMotes != null)
        {
            if (DustMotes.MaterialOverride is StandardMaterial3D stdMat)
            {
                _dustMaterial = (StandardMaterial3D)stdMat.Duplicate();
                DustMotes.MaterialOverride = _dustMaterial;
                _baseMoteColor = _dustMaterial.AlbedoColor;
            }

            if (DustMotes.ProcessMaterial is ParticleProcessMaterial procMat)
            {
                procMat.TurbulenceEnabled = true;
                procMat.TurbulenceNoiseStrength = 0.75f;
                procMat.TurbulenceNoiseScale = 3.5f;
                procMat.TurbulenceNoiseSpeed = new Vector3(0.35f, 0.45f, 0.35f);
                procMat.TurbulenceNoiseSpeedRandom = 0.5f;
                procMat.TurbulenceInfluenceMin = 0.12f;
                procMat.TurbulenceInfluenceMax = 0.3f;
                procMat.InitialVelocityMin = 0.6f;
                procMat.InitialVelocityMax = 1.6f;
                procMat.AngularVelocityMin = -35.0f;
                procMat.AngularVelocityMax = 35.0f;
                procMat.Gravity = new Vector3(0.08f, 0.16f, 0.06f);
                procMat.DampingMin = 0f;
                procMat.DampingMax = 0f;
            }
        }

        // Connect to SettingsManager for preset & particle scaling
        SettingsManager.GraphicsSettingsChanged += OnGraphicsSettingsChanged;
        ApplyQualitySettings();

        // Connect to AmbientEventManager signals
        if (AmbientEventManager.Instance != null)
        {
            AmbientEventManager.Instance.AmbientEventStarted += OnAmbientEventStarted;
            AmbientEventManager.Instance.AmbientEventEnded += OnAmbientEventEnded;
        }

        // Initialize sprinklers off
        SetSprinklersActive(false);

        GD.Print("[AmbientAtmosphere] Initialized ambient particles and store atmosphere system.");
    }

    public override void _ExitTree()
    {
        SettingsManager.GraphicsSettingsChanged -= OnGraphicsSettingsChanged;
        if (AmbientEventManager.Instance != null)
        {
            AmbientEventManager.Instance.AmbientEventStarted -= OnAmbientEventStarted;
            AmbientEventManager.Instance.AmbientEventEnded -= OnAmbientEventEnded;
        }

        if (_instance == this)
            _instance = null;
    }

    public override void _Process(double delta)
    {
        // Follow local camera in X and Z coordinates
        Camera3D camera = GetViewport()?.GetCamera3D();
        if (camera != null && GodotObject.IsInstanceValid(camera))
        {
            Vector3 camPos = camera.GlobalPosition;
            float targetX = Mathf.Clamp(camPos.X, StoreBoundsMin.X + 10f, StoreBoundsMax.X - 10f);
            float targetZ = Mathf.Clamp(camPos.Z, StoreBoundsMin.Z + 10f, StoreBoundsMax.Z - 10f);

            if (DustMotes != null)
            {
                // Position dust motes box around player at mid-height (Y centered around 4.5m)
                DustMotes.GlobalPosition = new Vector3(targetX, 4.5f, targetZ);
            }

            if (CeilingSprinklers != null && _sprinklersActive)
            {
                // Sprinklers emit from ceiling (Y ~ 13.0m)
                CeilingSprinklers.GlobalPosition = new Vector3(targetX, 13.0f, targetZ);
            }

            if (SprinklerMist != null && _sprinklersActive)
            {
                // Floor mist at ground level
                SprinklerMist.GlobalPosition = new Vector3(targetX, 0.2f, targetZ);
            }
        }
    }

    public void SetSprinklersActive(bool active)
    {
        _sprinklersActive = active;

        if (CeilingSprinklers != null)
        {
            CeilingSprinklers.Emitting = active;
            CeilingSprinklers.Visible = active;
            if (active)
            {
                CeilingSprinklers.Restart();
            }
        }

        if (SprinklerMist != null)
        {
            SprinklerMist.Emitting = active;
            SprinklerMist.Visible = active;
            if (active)
            {
                SprinklerMist.Restart();
            }
        }
    }

    private void OnAmbientEventStarted(string eventId, string displayName, string description, float duration)
    {
        if (eventId == "SprinklerMalfunction")
        {
            SetSprinklersActive(true);
        }
        else if (eventId == "LightsOut")
        {
            // Dim dust motes to cool dark blue/gray
            TweenMoteColor(new Color(0.28f, 0.38f, 0.55f, 0.20f), 1.2f);
        }
        else if (eventId == "PowerSurge")
        {
            // Brighten motes slightly during electrical surge
            TweenMoteColor(new Color(1.25f, 1.18f, 1.05f, 0.50f), 0.4f);
        }
    }

    private void OnAmbientEventEnded(string eventId)
    {
        if (eventId == "SprinklerMalfunction")
        {
            SetSprinklersActive(false);
        }

        // Smoothly restore base warm golden dust motes
        TweenMoteColor(_baseMoteColor, 1.5f);
    }

    private void TweenMoteColor(Color targetColor, float duration)
    {
        if (_dustMaterial == null) return;
        _colorTween?.Kill();
        _colorTween = CreateTween();
        _colorTween.TweenProperty(_dustMaterial, "albedo_color", targetColor, duration);
    }

    private void OnGraphicsSettingsChanged()
    {
        ApplyQualitySettings();
    }

    public void ApplyQualitySettings()
    {
        if (DustMotes == null) return;

        switch (SettingsManager.CurrentPreset)
        {
            case SettingsManager.GraphicsPreset.Low:
                DustMotes.Amount = 60;
                DustMotes.Visible = EnableDustMotes;
                if (CeilingSprinklers != null) CeilingSprinklers.Amount = 120;
                if (SprinklerMist != null) SprinklerMist.Amount = 20;
                break;

            case SettingsManager.GraphicsPreset.Medium:
                DustMotes.Amount = 140;
                DustMotes.Visible = EnableDustMotes;
                if (CeilingSprinklers != null) CeilingSprinklers.Amount = 240;
                if (SprinklerMist != null) SprinklerMist.Amount = 35;
                break;

            case SettingsManager.GraphicsPreset.High:
                DustMotes.Amount = 240;
                DustMotes.Visible = EnableDustMotes;
                if (CeilingSprinklers != null) CeilingSprinklers.Amount = 380;
                if (SprinklerMist != null) SprinklerMist.Amount = 50;
                break;

            case SettingsManager.GraphicsPreset.Ultra:
            default:
                DustMotes.Amount = 360;
                DustMotes.Visible = EnableDustMotes;
                if (CeilingSprinklers != null) CeilingSprinklers.Amount = 550;
                if (SprinklerMist != null) SprinklerMist.Amount = 65;
                break;
        }
    }
}
