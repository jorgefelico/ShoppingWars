using Godot;

public enum GamePhase
{
    Lobby,
    ShoppingTransition,
    Shopping,
    BattleTransition,
    BattleRoyale,
    RoundOver,
    GameOver
}

public partial class GameManager : Node
{
    private static GameManager _instance;
    public static GameManager Instance
    {
        get => GodotObject.IsInstanceValid(_instance) ? _instance : null;
        private set => _instance = value;
    }
    [Export] public float ShoppingTransitionDuration = 5.0f;
    [Export] public float ShoppingDuration = 30.0f;
    [Export] public float BattleTransitionDuration = 5.0f;
    [Export] public float BattleDuration = 60.0f;
    [Export] private LightmapGI _lightmap;
    [Export] private WorldEnvironment _worldEnvironment;
    [Export] public AudioStream BattleRoyaleSound;
    [Export] public AudioStream TransitionChime;
    [Export] public AudioStream ShoppingTransitionSound;
    [Export] public AudioStream BattleTransitionSound;
    [Export] public AudioStream LobbyMusic;
    [Export] public AudioStream BattleRoyaleMusic;
    [Export] public Godot.Collections.Array<AudioStream> LobbyPlaylist = new();
    [Export] public Godot.Collections.Array<AudioStream> BattleRoyalePlaylist = new();
    [Export] public bool ShufflePlaylists = true;
    [Export] public float MusicVolumeDb = -6.0f;

    [ExportGroup("Ceiling Speakers")]
    [Export] public bool UseCeilingSpeakers = true;
    [Export] public int CeilingSpeakerCount = 16;
    [Export] public float CeilingSpeakerHeight = 8.7f;
    [Export] public float SpeakerVolumeDb = -12.0f;
    [Export] public float SpeakerTransitionSoundVolumeDb = 1.5f;
    [Export] public float SpeakerVoiceVolumeDb = 4.5f;
    [Export] public float DuckedMusicVolumeDb = -34.0f;
    [Export] public float MusicDuckFadeDuration = 0.2f;
    [Export] public float MusicRestoreFadeDuration = 0.8f;
    [Export] public float SpeakerUnitSize = 6.0f;
    [Export] public float SpeakerVoiceUnitSize = 8.5f;
    [Export] public float SpeakerMaxDistance = 45.0f;
    [Export] public float SpeakerVoiceMaxDistance = 55.0f;
    [Export] public float SpeakerPanningStrength = 1.0f;
    [Export] public bool EnableAcousticPropagationDelay = true;
    [Export] public int SpeakerPlacementSeed = 42;
    [Export] public PackedScene CeilingSpeakerPrefab;

    public float EffectiveMusicVolumeDb => (_ceilingSpeakers.Count > 0 && UseCeilingSpeakers) ? SpeakerVolumeDb : MusicVolumeDb;
    public bool HasActiveCeilingSpeakers => UseCeilingSpeakers && (_ceilingSpeakerSFX.Count > 0 || _ceilingSpeakers.Count > 0 || _ceilingSpeakerVoice.Count > 0);

    private AudioStreamPlayer _audioPlayer;
    private AudioStreamPlayer _musicPlayer;
    private readonly System.Collections.Generic.List<AudioStreamPlayer3D> _ceilingSpeakers = new();
    private readonly System.Collections.Generic.List<AudioStreamPlayer3D> _ceilingSpeakerSFX = new();
    private readonly System.Collections.Generic.List<AudioStreamPlayer3D> _ceilingSpeakerVoice = new();
    private Node3D _ceilingSpeakersContainer;
    private Tween _musicTween;
    private Tween _duckTween;
    private bool _isMusicDucked = false;
    private Godot.Collections.Array<AudioStream> _activePlaylist;
    private int _currentTrackIndex = -1;
    public GamePhase CurrentPhase { get; private set; } = GamePhase.Lobby;
    public float TimeRemaining { get; private set; }
    public string WinnerName { get; private set; } = "";
    public bool IsDraw { get; private set; } = false;

    public class MatchAccolade
    {
        public string Title { get; set; } = "";
        public string Recipient { get; set; } = "";
        public string Description { get; set; } = "";
        public string Icon { get; set; } = "⭐";
    }

    private readonly System.Collections.Generic.List<MatchAccolade> _lastMatchAccolades = new();
    public System.Collections.Generic.IReadOnlyList<MatchAccolade> LastMatchAccolades => _lastMatchAccolades;

    public System.Collections.Generic.Dictionary<string, int> TotalCashSpent { get; } = new();
    public System.Collections.Generic.Dictionary<string, int> HomeRunsHit { get; } = new();
    public System.Collections.Generic.Dictionary<string, int> HazardsKilled { get; } = new();
    public System.Collections.Generic.Dictionary<string, float> LongestKillDistance { get; } = new();

    public void RecordCashSpent(string playerName, int amount)
    {
        if (string.IsNullOrEmpty(playerName) || amount <= 0) return;
        TotalCashSpent.TryGetValue(playerName, out int prev);
        TotalCashSpent[playerName] = prev + amount;
    }

    public void RecordHomeRun(string playerName)
    {
        if (string.IsNullOrEmpty(playerName)) return;
        HomeRunsHit.TryGetValue(playerName, out int prev);
        HomeRunsHit[playerName] = prev + 1;
    }

    public void RecordHazardKilled(string playerName)
    {
        if (string.IsNullOrEmpty(playerName)) return;
        HazardsKilled.TryGetValue(playerName, out int prev);
        HazardsKilled[playerName] = prev + 1;
    }

    public void RecordKillDistance(string playerName, float distance)
    {
        if (string.IsNullOrEmpty(playerName) || distance <= 0f) return;
        LongestKillDistance.TryGetValue(playerName, out float prev);
        if (distance > prev)
        {
            LongestKillDistance[playerName] = distance;
        }
    }

    public void ResetMatchAccoladeStats()
    {
        TotalCashSpent.Clear();
        HomeRunsHit.Clear();
        HazardsKilled.Clear();
        LongestKillDistance.Clear();
        _lastMatchAccolades.Clear();
    }

    public void ComputeMatchAccolades()
    {
        _lastMatchAccolades.Clear();

        // 1. Bargain Hunter MVP
        string topSpender = null;
        int maxSpent = 0;
        foreach (var kvp in TotalCashSpent)
        {
            if (kvp.Value > maxSpent)
            {
                maxSpent = kvp.Value;
                topSpender = kvp.Key;
            }
        }
        if (topSpender != null && maxSpent > 0)
        {
            _lastMatchAccolades.Add(new MatchAccolade
            {
                Title = "Bargain Hunter MVP",
                Recipient = topSpender,
                Description = $"Spent ${maxSpent} on store items",
                Icon = "💰"
            });
        }

        // 2. Home Run Champion
        string topBatter = null;
        int maxHomeRuns = 0;
        foreach (var kvp in HomeRunsHit)
        {
            if (kvp.Value > maxHomeRuns)
            {
                maxHomeRuns = kvp.Value;
                topBatter = kvp.Key;
            }
        }
        if (topBatter != null && maxHomeRuns > 0)
        {
            _lastMatchAccolades.Add(new MatchAccolade
            {
                Title = "Home Run Champion",
                Recipient = topBatter,
                Description = $"Deflected {maxHomeRuns} flying weapon{(maxHomeRuns > 1 ? "s" : "")}",
                Icon = "⚾"
            });
        }

        // 3. Janitor of the Match
        string topJanitor = null;
        int maxHazards = 0;
        foreach (var kvp in HazardsKilled)
        {
            if (kvp.Value > maxHazards)
            {
                maxHazards = kvp.Value;
                topJanitor = kvp.Key;
            }
        }
        if (topJanitor != null && maxHazards > 0)
        {
            _lastMatchAccolades.Add(new MatchAccolade
            {
                Title = "Janitor of the Match",
                Recipient = topJanitor,
                Description = $"Cleaned {maxHazards} store hazard{(maxHazards > 1 ? "s" : "")}",
                Icon = "🧹"
            });
        }

        // 4. Long-Bomb Sniper
        string topSniper = null;
        float maxDist = 0f;
        foreach (var kvp in LongestKillDistance)
        {
            if (kvp.Value > maxDist)
            {
                maxDist = kvp.Value;
                topSniper = kvp.Key;
            }
        }
        if (topSniper != null && maxDist >= 5.0f)
        {
            _lastMatchAccolades.Add(new MatchAccolade
            {
                Title = "Long-Bomb Sniper",
                Recipient = topSniper,
                Description = $"Longest throw K.O. from {maxDist:F1}m away",
                Icon = "🎯"
            });
        }
    }

    [Export] public int RoundsToWin = 2;
    private System.Collections.Generic.Dictionary<int, int> _roundWins = new();
    public int CurrentRound { get; private set; } = 1;
    public System.Collections.Generic.Dictionary<int, int> RoundWins => _roundWins;

    private float _syncTimer = 0f;
    private const float SyncInterval = 0.25f; // Sync state 4 times per second

    private bool _specialDropSpawned = false;
    private bool _shoppingHalfwayAnnounced = false;
    public PlayerController ActiveBountyPlayer { get; private set; } = null;

    public override void _Ready()
    {
        Instance = this;

        SettingsManager.EnsureAudioBuses();

        _audioPlayer = new AudioStreamPlayer();
        _audioPlayer.Bus = "Intercom";
        AddChild(_audioPlayer);

        if (ManagerAnnouncer.Instance == null)
        {
            var announcer = new ManagerAnnouncer { Name = "ManagerAnnouncer" };
            AddChild(announcer);
        }

        if (TransitionChime == null)
        {
            string[] candidatePaths = {
                "res://Sounds/store_chime.wav",
            };
            foreach (var path in candidatePaths)
            {
                if (ResourceLoader.Exists(path) || FileAccess.FileExists(path))
                {
                    TransitionChime = GD.Load<AudioStream>(path);
                    break;
                }
            }
        }

        // Populate default Lobby/Shopping playlist if empty
        if (LobbyPlaylist.Count == 0)
        {
            if (LobbyMusic != null) LobbyPlaylist.Add(LobbyMusic);
            AddTrackIfValid(LobbyPlaylist, "res://Sounds/Music/Velvet_Sunday.mp3");
        }

        // Populate default Battle Royale playlist if empty
        if (BattleRoyalePlaylist.Count == 0)
        {
            if (BattleRoyaleMusic != null) BattleRoyalePlaylist.Add(BattleRoyaleMusic);
            AddTrackIfValid(BattleRoyalePlaylist, "res://Sounds/Music/Overdrive_Takedown.mp3");
        }

        foreach (var stream in LobbyPlaylist) DisableStreamLoop(stream);
        foreach (var stream in BattleRoyalePlaylist) DisableStreamLoop(stream);

        if (CeilingSpeakerPrefab == null)
        {
            if (ResourceLoader.Exists("res://Prefabs/CeilingSpeaker.tscn") || FileAccess.FileExists("res://Prefabs/CeilingSpeaker.tscn"))
            {
                CeilingSpeakerPrefab = GD.Load<PackedScene>("res://Prefabs/CeilingSpeaker.tscn");
            }
        }

        if (UseCeilingSpeakers)
        {
            InitializeCeilingSpeakers();
        }

        // Only create 2D music player if ceiling speakers are not used or not available
        if (_ceilingSpeakers.Count == 0)
        {
            _musicPlayer = new AudioStreamPlayer();
            _musicPlayer.Bus = "Music";
            _musicPlayer.VolumeDb = MusicVolumeDb;
            _musicPlayer.Finished += OnMusicTrackFinished;
            AddChild(_musicPlayer);
        }

        PlayMusicForPhase(CurrentPhase);

        if (ArenaZoneManager.Instance == null)
        {
            var zone = new ArenaZoneManager();
            zone.Name = "ArenaZoneManager";
            AddChild(zone);
        }

        var dressing = new SupermarketDressing();
        dressing.Name = "SupermarketDressing";
        AddChild(dressing);

        if (!Multiplayer.IsServer())
        {
            // Client requests current authoritative state from host immediately on load
            if (Multiplayer.HasMultiplayerPeer())
            {
                RpcId(1, nameof(RpcRequestSyncState));
            }
        }

        // Welcome shoppers to the lobby shortly after level loads
        GetTree().CreateTimer(1.2f).Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(this) && CurrentPhase == GamePhase.Lobby)
            {
                ManagerAnnouncer.Instance?.AnnouncePhase(GamePhase.Lobby);
            }
        };
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }

        if (_ceilingSpeakers.Count > 0)
        {
            _ceilingSpeakers[0].Finished -= OnMusicTrackFinished;
        }
        if (_musicPlayer != null)
        {
            _musicPlayer.Finished -= OnMusicTrackFinished;
        }
        if (_musicTween != null && _musicTween.IsValid())
        {
            _musicTween.Kill();
        }
    }

    public override void _Process(double delta)
    {
        if (CurrentPhase == GamePhase.Lobby || CurrentPhase == GamePhase.GameOver) return;

        if (Multiplayer.IsServer())
        {
            TimeRemaining -= (float)delta;

            _syncTimer += (float)delta;
            if (_syncTimer >= SyncInterval)
            {
                _syncTimer = 0f;
                if (Multiplayer.HasMultiplayerPeer())
                {
                    Rpc(nameof(RpcSyncState), (int)CurrentPhase, TimeRemaining, WinnerName, IsDraw);
                }
            }

            if (CurrentPhase == GamePhase.ShoppingTransition && TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                StartShoppingPhase();
            }
            else if (CurrentPhase == GamePhase.Shopping)
            {
                if (!_shoppingHalfwayAnnounced && TimeRemaining <= ShoppingDuration * 0.5f && TimeRemaining > 2.0f)
                {
                    _shoppingHalfwayAnnounced = true;
                    if (Multiplayer.HasMultiplayerPeer())
                    {
                        Rpc(nameof(RpcSyncShoppingHalfway));
                    }
                    else
                    {
                        RpcSyncShoppingHalfway();
                    }
                }

                if (TimeRemaining <= 0f)
                {
                    TimeRemaining = 0f;
                    StartBattleTransition();
                }
            }
            else if (CurrentPhase == GamePhase.BattleTransition && TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                StartBattleRoyalePhase();
            }
            else if (CurrentPhase == GamePhase.BattleRoyale)
            {
                if (!_specialDropSpawned && TimeRemaining <= BattleDuration * 0.55f)
                {
                    _specialDropSpawned = true;
                    SpawnManagersSpecialDrop();
                }
                CheckBattleRoyaleOutcome();
            }
            else if (CurrentPhase == GamePhase.RoundOver && TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                ResetForNewRound();
                StartShoppingTransition();
            }
        }
        else
        {
            // On clients, smoothly decrement local timer between server updates
            if (TimeRemaining > 0f)
            {
                TimeRemaining = Mathf.Max(0f, TimeRemaining - (float)delta);
            }
        }
    }

    private void CheckBattleRoyaleOutcome()
    {
        if (!Multiplayer.IsServer()) return;

        var allPlayers = GetAllPlayers();
        if (allPlayers.Count == 0) return;

        var livingPlayers = GetLivingPlayers();

        // If match started with 2+ players, check if only 1 remains (Last Man Standing)
        if (allPlayers.Count >= 2)
        {
            if (livingPlayers.Count == 1)
            {
                GD.Print($"[GameManager] BattleRoyale Last Shopper Standing: '{livingPlayers[0].PlayerName}' won! (Total players: {allPlayers.Count})");
                EndRound(livingPlayers[0].PlayerName, false);
                return;
            }
            else if (livingPlayers.Count == 0)
            {
                GD.Print($"[GameManager] BattleRoyale All Shoppers Eliminated (Draw). Total players: {allPlayers.Count}");
                EndRound("", true);
                return;
            }
        }
        else if (allPlayers.Count == 1)
        {
            // Solo play / test mode
            if (livingPlayers.Count == 0)
            {
                EndRound("", true);
                return;
            }
        }

        // Check if Battle Royale timer ran out
        if (TimeRemaining <= 0f)
        {
            TimeRemaining = 0f;

            if (livingPlayers.Count == 1)
            {
                EndRound(livingPlayers[0].PlayerName, false);
            }
            else if (livingPlayers.Count > 1)
            {
                // Winner decided by highest remaining health
                PlayerController highestHpPlayer = livingPlayers[0];
                bool tied = false;

                for (int i = 1; i < livingPlayers.Count; i++)
                {
                    Health curH = livingPlayers[i].Health ?? livingPlayers[i].GetNodeOrNull<Health>("Health");
                    Health topH = highestHpPlayer.Health ?? highestHpPlayer.GetNodeOrNull<Health>("Health");
                    int curHp = curH != null ? curH.CurrentHealth : 0;
                    int topHp = topH != null ? topH.CurrentHealth : 0;
                    if (curHp > topHp)
                    {
                        highestHpPlayer = livingPlayers[i];
                        tied = false;
                    }
                    else if (curHp == topHp)
                    {
                        tied = true;
                    }
                }

                if (tied)
                {
                    EndRound("TIE", true);
                }
                else
                {
                    EndRound(highestHpPlayer.PlayerName, false);
                }
            }
            else
            {
                EndRound("", true);
            }
        }
    }

    public System.Collections.Generic.List<PlayerController> GetAllPlayers()
    {
        var list = new System.Collections.Generic.List<PlayerController>();
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc && GodotObject.IsInstanceValid(pc) && pc.IsInsideTree())
                {
                    list.Add(pc);
                }
            }
        }
        return list;
    }

    public System.Collections.Generic.List<PlayerController> GetLivingPlayers()
    {
        var list = new System.Collections.Generic.List<PlayerController>();
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            foreach (Node node in tree.GetNodesInGroup("Players"))
            {
                if (node is PlayerController pc && GodotObject.IsInstanceValid(pc) && pc.IsInsideTree())
                {
                    Health health = pc.Health ?? pc.GetNodeOrNull<Health>("Health");
                    if (health != null && !health.IsDead && health.CurrentHealth > 0)
                    {
                        list.Add(pc);
                    }
                }
            }
        }
        return list;
    }

    public void StartShoppingTransition()
    {
        if (!Multiplayer.IsServer()) return;

        WinnerName = "";
        IsDraw = false;

        // Scatter/teleport players to spread-out department spawn points across the store so they don't start packed at ReadyUp!
        ScatterPlayersToSpawnPoints();

        // Spawn AI rival shopper bots in Solo Practice mode for combat training
        if (NetworkManager.Instance != null && NetworkManager.Instance.IsSoloPractice)
        {
            SpawnShopperBots(2);
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncState), (int)GamePhase.ShoppingTransition, ShoppingTransitionDuration, "", false);
        }
        else
        {
            RpcSyncState((int)GamePhase.ShoppingTransition, ShoppingTransitionDuration, "", false);
        }
        GD.Print($"[GameManager] PRE-PHASE 1: SHOPPING TRANSITION STARTED ({ShoppingTransitionDuration}s)!");
    }

    public void SpawnShopperBots(int count = 2)
    {
        if (!Multiplayer.IsServer()) return;
        var scene = GetTree().CurrentScene;
        if (scene == null) return;

        foreach (Node b in GetTree().GetNodesInGroup("Bots"))
        {
            if (GodotObject.IsInstanceValid(b)) b.QueueFree();
        }

        string[] botNames = { "Bot Bob", "Bot Karen", "Bot Kevin" };
        Vector3[] spawnLocs = {
            new Vector3(-14f, 0.2f, 18f),
            new Vector3(20f, 0.2f, -12f),
            new Vector3(6f, 0.2f, 26f)
        };

        for (int i = 0; i < Mathf.Min(count, botNames.Length); i++)
        {
            var bot = new ShopperBot
            {
                Name = $"ShopperBot_{i}",
                BotName = botNames[i]
            };
            scene.AddChild(bot);
            bot.GlobalPosition = spawnLocs[i];
            GD.Print($"[GameManager] Spawned rival AI shopper {botNames[i]} at {spawnLocs[i]} for practice combat!");
        }
    }

    public void StartShoppingPhase()
    {
        if (!Multiplayer.IsServer()) return;

        if (CurrentPhase == GamePhase.Lobby)
        {
            StartShoppingTransition();
            return;
        }

        WinnerName = "";
        IsDraw = false;
        _shoppingHalfwayAnnounced = false;

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncState), (int)GamePhase.Shopping, ShoppingDuration, "", false);
        }
        else
        {
            RpcSyncState((int)GamePhase.Shopping, ShoppingDuration, "", false);
        }
        GD.Print("[GameManager] PHASE 1: SHOPPING STARTED!");
    }

    public void StartBattleTransition()
    {
        if (!Multiplayer.IsServer()) return;

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncState), (int)GamePhase.BattleTransition, BattleTransitionDuration, "", false);
        }
        else
        {
            RpcSyncState((int)GamePhase.BattleTransition, BattleTransitionDuration, "", false);
        }
        GD.Print($"[GameManager] PRE-PHASE 2: BATTLE ROYALE TRANSITION STARTED ({BattleTransitionDuration}s)!");
    }

    public void EndRound(string winnerName, bool isDraw)
    {
        if (!Multiplayer.IsServer()) return;
        if (CurrentPhase == GamePhase.RoundOver || CurrentPhase == GamePhase.GameOver) return;

        // Immediately set phase and timer on server to prevent duplicate calls from physics/process frames
        CurrentPhase = GamePhase.RoundOver;
        TimeRemaining = 5.0f;
        WinnerName = winnerName;
        IsDraw = isDraw;

        int winnerId = -1;
        if (!isDraw)
        {
            var allPlayers = GetAllPlayers();
            foreach (var p in allPlayers)
            {
                if (p.PlayerName == winnerName)
                {
                    if (int.TryParse(p.Name, out int id))
                    {
                        winnerId = id;
                        break;
                    }
                }
            }

            if (winnerId == -1 && !string.IsNullOrEmpty(winnerName))
            {
                winnerId = 1;
            }

            if (winnerId != -1)
            {
                if (!_roundWins.ContainsKey(winnerId)) _roundWins[winnerId] = 0;
                _roundWins[winnerId]++;
                
                SyncRoundState();

                if (_roundWins[winnerId] >= RoundsToWin)
                {
                    EndGame(winnerName, false);
                    return;
                }
            }
        }
        
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncState), (int)GamePhase.RoundOver, 5.0f, winnerName, isDraw);
        }
        else
        {
            RpcSyncState((int)GamePhase.RoundOver, 5.0f, winnerName, isDraw);
        }
        GD.Print($"[GameManager] ROUND {CurrentRound} OVER! Winner: '{(isDraw ? "DRAW" : winnerName)}'");
    }

    public void AdvanceToNextRound()
    {
        if (!Multiplayer.IsServer()) return;
        if (CurrentPhase != GamePhase.RoundOver) return;

        TimeRemaining = 0f;
        ResetForNewRound();
        StartShoppingTransition();
    }

    private void SyncRoundState()
    {
        var keys = new Godot.Collections.Array<int>();
        var values = new Godot.Collections.Array<int>();
        foreach(var kvp in _roundWins)
        {
            keys.Add(kvp.Key);
            values.Add(kvp.Value);
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncRoundState), CurrentRound, keys, values);
        }
        else
        {
            RpcSyncRoundState(CurrentRound, keys, values);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncRoundState(int round, Godot.Collections.Array<int> keys, Godot.Collections.Array<int> values)
    {
        CurrentRound = round;
        _roundWins.Clear();
        for(int i = 0; i < keys.Count; i++)
        {
            _roundWins[keys[i]] = values[i];
        }
    }

    public void ScatterPlayersToSpawnPoints()
    {
        Node3D spawnPointsNode = Utils.GetSpawnPoints(GetTree().CurrentScene);
        int spawnCount = (spawnPointsNode != null) ? spawnPointsNode.GetChildCount() : 0;

        var allPlayers = GetAllPlayers();
        for (int i = 0; i < allPlayers.Count; i++)
        {
            PlayerController p = allPlayers[i];
            Vector3 spawnPos = new Vector3(0, 2.5f, 0);
            if (spawnPointsNode != null && spawnCount > 0)
            {
                int spawnIdx = i % spawnCount;
                if (spawnPointsNode.GetChild(spawnIdx) is Node3D marker)
                {
                    spawnPos = marker.GlobalPosition;
                }
            }
            p.ResetForNewRound(spawnPos);
        }
    }

    public void ResetForNewRound()
    {
        CurrentRound++;
        SyncRoundState();

        _specialDropSpawned = false;
        _shoppingHalfwayAnnounced = false;
        ActiveBountyPlayer = null;
        DespawnSpecialDrop();

        AmbientEventManager.Instance?.ResetEvents();
        ArenaZoneManager.Instance?.ResetZone();

        ScatterPlayersToSpawnPoints();
    }

    public void StartBattleRoyalePhase()
    {
        if (!Multiplayer.IsServer()) return;

        _specialDropSpawned = false;
        ActiveBountyPlayer = null;

        if (CurrentPhase == GamePhase.Shopping)
        {
            StartBattleTransition();
            return;
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncState), (int)GamePhase.BattleRoyale, BattleDuration, "", false);
        }
        else
        {
            RpcSyncState((int)GamePhase.BattleRoyale, BattleDuration, "", false);
        }
        GD.Print("[GameManager] PHASE 2: BATTLE ROYALE STARTED!");
    }

    public void EndGame(string winnerName, bool isDraw)
    {
        if (!Multiplayer.IsServer()) return;
        if (CurrentPhase == GamePhase.GameOver) return;

        CurrentPhase = GamePhase.GameOver;
        TimeRemaining = 0f;
        WinnerName = winnerName;
        IsDraw = isDraw;

        ComputeMatchAccolades();
        string[] titles = new string[_lastMatchAccolades.Count];
        string[] recipients = new string[_lastMatchAccolades.Count];
        string[] descs = new string[_lastMatchAccolades.Count];
        string[] icons = new string[_lastMatchAccolades.Count];
        for (int i = 0; i < _lastMatchAccolades.Count; i++)
        {
            titles[i] = _lastMatchAccolades[i].Title;
            recipients[i] = _lastMatchAccolades[i].Recipient;
            descs[i] = _lastMatchAccolades[i].Description;
            icons[i] = _lastMatchAccolades[i].Icon;
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncGameOver), winnerName, isDraw, titles, recipients, descs, icons);
        }
        else
        {
            RpcSyncGameOver(winnerName, isDraw, titles, recipients, descs, icons);
        }
        GD.Print($"[GameManager] PHASE 3: GAME OVER! Winner: '{(isDraw ? "DRAW" : winnerName)}'");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcRequestSyncState()
    {
        if (!Multiplayer.IsServer()) return;
        long senderId = Multiplayer.GetRemoteSenderId();
        RpcId(senderId, nameof(RpcSyncState), (int)CurrentPhase, TimeRemaining, WinnerName, IsDraw);
        AmbientEventManager.Instance?.SyncStateToClient(senderId);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncState(int phaseIndex, float serverTimeRemaining, string winnerName = "", bool isDraw = false)
    {
        GamePhase newPhase = (GamePhase)phaseIndex;
        WinnerName = winnerName;
        IsDraw = isDraw;

        if (CurrentPhase != newPhase)
        {
            CurrentPhase = newPhase;

            if (newPhase == GamePhase.Lobby)
            {
                AmbientEventManager.Instance?.ResetEvents();
            }

            if (newPhase == GamePhase.GameOver)
            {
                AmbientEventManager.Instance?.ResetEvents();
            }

            PlayMusicForPhase(newPhase);

            EmitSignal(SignalName.GamePhaseChanged);
            GD.Print($"[GameManager] Phase synced to: {CurrentPhase} (Winner: {WinnerName})");
            ManagerAnnouncer.Instance?.AnnouncePhase(newPhase);
        }

        TimeRemaining = serverTimeRemaining;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncGameOver(string winnerName, bool isDraw, string[] titles, string[] recipients, string[] descs, string[] icons)
    {
        WinnerName = winnerName;
        IsDraw = isDraw;
        CurrentPhase = GamePhase.GameOver;
        TimeRemaining = 0f;

        _lastMatchAccolades.Clear();
        if (titles != null)
        {
            for (int i = 0; i < titles.Length; i++)
            {
                _lastMatchAccolades.Add(new MatchAccolade
                {
                    Title = titles[i],
                    Recipient = i < recipients.Length ? recipients[i] : "",
                    Description = i < descs.Length ? descs[i] : "",
                    Icon = i < icons.Length ? icons[i] : "⭐"
                });
            }
        }

        AmbientEventManager.Instance?.ResetEvents();
        PlayMusicForPhase(GamePhase.GameOver);

        EmitSignal(SignalName.GamePhaseChanged);
        EmitSignal(SignalName.GameOverDeclared, winnerName, isDraw);
        GD.Print($"[GameManager] GameOver Synced! Winner: '{winnerName}', IsDraw: {isDraw}");
        ManagerAnnouncer.Instance?.AnnounceVictory(winnerName, isDraw);
    }

    private void AddTrackIfValid(Godot.Collections.Array<AudioStream> playlist, string resPath)
    {
        if (string.IsNullOrEmpty(resPath)) return;
        if (ResourceLoader.Exists(resPath) || FileAccess.FileExists(resPath))
        {
            try
            {
                AudioStream stream = GD.Load<AudioStream>(resPath);
                if (stream != null && !playlist.Contains(stream))
                {
                    DisableStreamLoop(stream);
                    playlist.Add(stream);
                }
            }
            catch (System.Exception ex)
            {
                GD.PrintErr($"[GameManager] Failed to load audio track '{resPath}': {ex.Message}");
            }
        }
    }

    private static void DisableStreamLoop(AudioStream stream)
    {
        if (stream is AudioStreamMP3 mp3)
        {
            mp3.Loop = false;
        }
        else if (stream is AudioStreamOggVorbis ogg)
        {
            ogg.Loop = false;
        }
    }

    private void OnMusicTrackFinished()
    {
        if (_activePlaylist == null || _activePlaylist.Count == 0) return;
        AdvancePlaylist(0.3f);
    }

    public void AdvancePlaylist(float fadeDuration = 0.5f)
    {
        if (_activePlaylist == null || _activePlaylist.Count == 0) return;

        if (_activePlaylist.Count == 1)
        {
            _currentTrackIndex = 0;
        }
        else if (ShufflePlaylists)
        {
            int nextIndex;
            int attempts = 0;
            do
            {
                nextIndex = (int)(GD.Randi() % (uint)_activePlaylist.Count);
                attempts++;
            } while (nextIndex == _currentTrackIndex && attempts < 10);
            _currentTrackIndex = nextIndex;
        }
        else
        {
            _currentTrackIndex = (_currentTrackIndex + 1) % _activePlaylist.Count;
        }

        AudioStream nextTrack = _activePlaylist[_currentTrackIndex];
        PlayMusicTrack(nextTrack, fadeDuration);
    }

    public void PlayMusicForPhase(GamePhase phase)
    {
        Godot.Collections.Array<AudioStream> targetPlaylist = null;
        float fade = 0.5f;

        switch (phase)
        {
            case GamePhase.Lobby:
            case GamePhase.ShoppingTransition:
            case GamePhase.Shopping:
            case GamePhase.BattleTransition:
                targetPlaylist = LobbyPlaylist;
                fade = 1.0f;
                break;

            case GamePhase.BattleRoyale:
                targetPlaylist = BattleRoyalePlaylist;
                fade = 0.4f;
                break;

            case GamePhase.GameOver:
                _activePlaylist = null;
                FadeOutMusic(1.5f);
                return;
        }

        if (targetPlaylist == null || targetPlaylist.Count == 0)
        {
            FadeOutMusic(0.5f);
            return;
        }

        bool isMusicPlaying = (_ceilingSpeakers.Count > 0)
            ? _ceilingSpeakers[0].Playing
            : (_musicPlayer != null && _musicPlayer.Playing);

        // If transitioning between Lobby and Shopping (both use LobbyPlaylist) and a track is already playing, keep it playing smoothly!
        if (_activePlaylist == targetPlaylist && isMusicPlaying)
        {
            return;
        }

        _activePlaylist = targetPlaylist;
        _currentTrackIndex = (ShufflePlaylists && _activePlaylist.Count > 1)
            ? (int)(GD.Randi() % (uint)_activePlaylist.Count)
            : 0;

        AudioStream selectedTrack = _activePlaylist[_currentTrackIndex];
        PlayMusicTrack(selectedTrack, fade);
    }

    public void PlayMusicTrack(AudioStream track, float fadeDuration = 0.5f)
    {
        if (track == null) return;
        if (_ceilingSpeakers.Count == 0 && _musicPlayer == null) return;

        bool isPlayingThisTrack = (_ceilingSpeakers.Count > 0)
            ? (_ceilingSpeakers[0].Stream == track && _ceilingSpeakers[0].Playing)
            : (_musicPlayer != null && _musicPlayer.Stream == track && _musicPlayer.Playing);

        if (isPlayingThisTrack)
        {
            if (_musicTween != null && _musicTween.IsValid())
            {
                _musicTween.Kill();
            }
            if (!_isMusicDucked)
            {
                SetMusicVolume(EffectiveMusicVolumeDb);
            }
            return;
        }

        if (_musicTween != null && _musicTween.IsValid())
        {
            _musicTween.Kill();
        }

        bool anyPlaying = (_ceilingSpeakers.Count > 0)
            ? _ceilingSpeakers[0].Playing
            : (_musicPlayer != null && _musicPlayer.Playing);

        if (anyPlaying && fadeDuration > 0f)
        {
            float halfFade = fadeDuration * 0.5f;
            _musicTween = CreateTween();
            _musicTween.SetParallel(true);

            if (_ceilingSpeakers.Count > 0)
            {
                foreach (var speaker in _ceilingSpeakers)
                {
                    if (GodotObject.IsInstanceValid(speaker) && speaker.IsInsideTree())
                    {
                        _musicTween.TweenProperty(speaker, "volume_db", -80.0f, halfFade);
                    }
                }
            }
            if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer) && _musicPlayer.IsInsideTree())
            {
                _musicTween.TweenProperty(_musicPlayer, "volume_db", -80.0f, halfFade);
            }

            _musicTween.Chain().TweenCallback(Callable.From(() =>
            {
                StartSpeakersTrack(track);
                Tween inTween = CreateTween();
                inTween.SetParallel(true);
                float targetVol = _isMusicDucked ? DuckedMusicVolumeDb : EffectiveMusicVolumeDb;

                if (_ceilingSpeakers.Count > 0)
                {
                    foreach (var speaker in _ceilingSpeakers)
                    {
                        if (GodotObject.IsInstanceValid(speaker) && speaker.IsInsideTree())
                        {
                            inTween.TweenProperty(speaker, "volume_db", targetVol, halfFade);
                        }
                    }
                }
                if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer) && _musicPlayer.IsInsideTree())
                {
                    inTween.TweenProperty(_musicPlayer, "volume_db", targetVol, halfFade);
                }
            }));
        }
        else
        {
            StartSpeakersTrack(track);
            SetMusicVolume(_isMusicDucked ? DuckedMusicVolumeDb : EffectiveMusicVolumeDb);
        }
    }

    private void StartSpeakersTrack(AudioStream track)
    {
        if (_ceilingSpeakers.Count > 0)
        {
            foreach (var speaker in _ceilingSpeakers)
            {
                if (GodotObject.IsInstanceValid(speaker))
                {
                    speaker.Stream = track;
                    speaker.Play();
                }
            }
        }
        if (_musicPlayer != null && _ceilingSpeakers.Count == 0 && GodotObject.IsInstanceValid(_musicPlayer))
        {
            _musicPlayer.Stream = track;
            _musicPlayer.Play();
        }
    }

    private void SetMusicVolume(float volumeDb)
    {
        foreach (var speaker in _ceilingSpeakers)
        {
            if (GodotObject.IsInstanceValid(speaker))
            {
                speaker.VolumeDb = volumeDb;
            }
        }
        if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer))
        {
            _musicPlayer.VolumeDb = volumeDb;
        }
    }

    public void FadeOutMusic(float duration = 1.0f)
    {
        _isMusicDucked = false;
        if (_duckTween != null && _duckTween.IsValid())
        {
            _duckTween.Kill();
        }

        bool anyPlaying = (_ceilingSpeakers.Count > 0)
            ? _ceilingSpeakers[0].Playing
            : (_musicPlayer != null && _musicPlayer.Playing);

        if (!anyPlaying) return;

        if (_musicTween != null && _musicTween.IsValid())
        {
            _musicTween.Kill();
        }

        _musicTween = CreateTween();
        _musicTween.SetParallel(true);

        if (_ceilingSpeakers.Count > 0)
        {
            foreach (var speaker in _ceilingSpeakers)
            {
                if (GodotObject.IsInstanceValid(speaker) && speaker.IsInsideTree())
                {
                    _musicTween.TweenProperty(speaker, "volume_db", -80.0f, duration);
                }
            }
        }
        if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer) && _musicPlayer.IsInsideTree())
        {
            _musicTween.TweenProperty(_musicPlayer, "volume_db", -80.0f, duration);
        }

        _musicTween.Chain().TweenCallback(Callable.From(() =>
        {
            foreach (var speaker in _ceilingSpeakers)
            {
                speaker.Stop();
                speaker.Stream = null;
            }
            if (_musicPlayer != null)
            {
                _musicPlayer.Stop();
                _musicPlayer.Stream = null;
            }
        }));
    }

    private void InitializeCeilingSpeakers()
    {
        if (!UseCeilingSpeakers) return;

        _ceilingSpeakers.Clear();
        _ceilingSpeakerSFX.Clear();
        _ceilingSpeakerVoice.Clear();

        // 1. Check if there are already speaker instances placed in the scene tree
        var existingSpeakers = GetTree().GetNodesInGroup("CeilingSpeakers");
        if (existingSpeakers.Count > 0)
        {
            foreach (var node in existingSpeakers)
            {
                AudioStreamPlayer3D player = node as AudioStreamPlayer3D ?? node.GetNodeOrNull<AudioStreamPlayer3D>("AudioPlayer");
                if (player != null && !_ceilingSpeakers.Contains(player))
                {
                    _ceilingSpeakers.Add(player);
                }

                AudioStreamPlayer3D sfx = node.GetNodeOrNull<AudioStreamPlayer3D>("SFXPlayer");
                if (sfx != null && !_ceilingSpeakerSFX.Contains(sfx))
                {
                    _ceilingSpeakerSFX.Add(sfx);
                }

                AudioStreamPlayer3D voice = node.GetNodeOrNull<AudioStreamPlayer3D>("VoicePlayer");
                if (voice != null && !_ceilingSpeakerVoice.Contains(voice))
                {
                    _ceilingSpeakerVoice.Add(voice);
                }
            }
            if (_ceilingSpeakers.Count > 0)
            {
                SetupSpeakerPlayers();
                return;
            }
        }

        // 2. Locate or create CeilingSpeakers container in store Interior
        Node storeRoot = GetTree().CurrentScene ?? GetParent();
        Node interior = storeRoot?.FindChild("Interior", true, false) ?? storeRoot;
        if (interior == null) return;

        _ceilingSpeakersContainer = interior.FindChild("CeilingSpeakers", false, false) as Node3D;
        if (_ceilingSpeakersContainer == null)
        {
            _ceilingSpeakersContainer = new Node3D { Name = "CeilingSpeakers" };
            interior.AddChild(_ceilingSpeakersContainer);
        }

        // Check if container already has children
        foreach (Node child in _ceilingSpeakersContainer.GetChildren())
        {
            AudioStreamPlayer3D player = child as AudioStreamPlayer3D ?? child.GetNodeOrNull<AudioStreamPlayer3D>("AudioPlayer");
            if (player != null && !_ceilingSpeakers.Contains(player))
            {
                _ceilingSpeakers.Add(player);
            }

            AudioStreamPlayer3D sfx = child.GetNodeOrNull<AudioStreamPlayer3D>("SFXPlayer");
            if (sfx != null && !_ceilingSpeakerSFX.Contains(sfx))
            {
                _ceilingSpeakerSFX.Add(sfx);
            }

            AudioStreamPlayer3D voice = child.GetNodeOrNull<AudioStreamPlayer3D>("VoicePlayer");
            if (voice != null && !_ceilingSpeakerVoice.Contains(voice))
            {
                _ceilingSpeakerVoice.Add(voice);
            }
        }

        if (_ceilingSpeakers.Count > 0)
        {
            SetupSpeakerPlayers();
            return;
        }

        // 3. Generate randomized ceiling speakers throughout store interior
        SpawnRandomCeilingSpeakers();
    }

    private void SpawnRandomCeilingSpeakers()
    {
        RandomNumberGenerator rand = new();
        if (SpeakerPlacementSeed != 0)
        {
            rand.Seed = (ulong)SpeakerPlacementSeed;
        }
        else
        {
            rand.Randomize();
        }

        int cols = 4;
        int rows = 4;
        float xMin = -65.0f;
        float xMax = 65.0f;
        float zMin = -50.0f;
        float zMax = 50.0f;

        float cellWidth = (xMax - xMin) / cols;
        float cellDepth = (zMax - zMin) / rows;

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float cellCenterX = xMin + (c + 0.5f) * cellWidth;
                float cellCenterZ = zMin + (r + 0.5f) * cellDepth;

                float jitterX = rand.RandfRange(-cellWidth * 0.25f, cellWidth * 0.25f);
                float jitterZ = rand.RandfRange(-cellDepth * 0.25f, cellDepth * 0.25f);

                Vector3 pos = new Vector3(cellCenterX + jitterX, CeilingSpeakerHeight, cellCenterZ + jitterZ);

                Node3D speakerNode = null;
                AudioStreamPlayer3D player = null;
                AudioStreamPlayer3D sfxPlayer = null;
                AudioStreamPlayer3D voicePlayer = null;

                if (CeilingSpeakerPrefab != null)
                {
                    speakerNode = CeilingSpeakerPrefab.Instantiate<Node3D>();
                    player = speakerNode.GetNodeOrNull<AudioStreamPlayer3D>("AudioPlayer") ?? (speakerNode as AudioStreamPlayer3D);
                    sfxPlayer = speakerNode.GetNodeOrNull<AudioStreamPlayer3D>("SFXPlayer");
                    voicePlayer = speakerNode.GetNodeOrNull<AudioStreamPlayer3D>("VoicePlayer");
                }

                if (speakerNode == null)
                {
                    speakerNode = CreateProceduralSpeakerNode(out player, out sfxPlayer, out voicePlayer);
                }

                speakerNode.Name = $"CeilingSpeaker_{r * cols + c + 1}";
                speakerNode.AddToGroup("CeilingSpeakers");
                _ceilingSpeakersContainer.AddChild(speakerNode);
                speakerNode.Position = pos;

                if (player != null)
                {
                    ConfigureSpeakerAudioPlayer(player);
                    _ceilingSpeakers.Add(player);
                }

                if (sfxPlayer != null)
                {
                    ConfigureSpeakerSFXPlayer(sfxPlayer);
                    _ceilingSpeakerSFX.Add(sfxPlayer);
                }

                if (voicePlayer != null)
                {
                    ConfigureSpeakerVoicePlayer(voicePlayer);
                    _ceilingSpeakerVoice.Add(voicePlayer);
                }
            }
        }

        SetupSpeakerPlayers();
        GD.Print($"[GameManager] Spawned {_ceilingSpeakers.Count} randomized ceiling speakers (SFX: {_ceilingSpeakerSFX.Count}, Voice: {_ceilingSpeakerVoice.Count}) across store interior.");
    }

    private Node3D CreateProceduralSpeakerNode(out AudioStreamPlayer3D player, out AudioStreamPlayer3D sfxPlayer, out AudioStreamPlayer3D voicePlayer)
    {
        Node3D speakerRoot = new Node3D();

        MeshInstance3D stem = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.35f },
            Position = new Vector3(0, -0.175f, 0)
        };
        speakerRoot.AddChild(stem);

        MeshInstance3D housing = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.32f, Height = 0.22f },
            Position = new Vector3(0, -0.44f, 0)
        };
        speakerRoot.AddChild(housing);

        MeshInstance3D grill = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = 0.03f },
            Position = new Vector3(0, -0.55f, 0)
        };
        speakerRoot.AddChild(grill);

        MeshInstance3D led = new MeshInstance3D
        {
            Name = "BroadcastLed",
            Mesh = new SphereMesh { Radius = 0.02f, Height = 0.04f },
            Position = new Vector3(0, -0.565f, 0.2f)
        };
        speakerRoot.AddChild(led);

        player = new AudioStreamPlayer3D
        {
            Name = "AudioPlayer",
            Position = new Vector3(0, -0.56f, 0)
        };
        speakerRoot.AddChild(player);

        sfxPlayer = new AudioStreamPlayer3D
        {
            Name = "SFXPlayer",
            Position = new Vector3(0, -0.56f, 0)
        };
        speakerRoot.AddChild(sfxPlayer);

        voicePlayer = new AudioStreamPlayer3D
        {
            Name = "VoicePlayer",
            Position = new Vector3(0, -0.56f, 0)
        };
        speakerRoot.AddChild(voicePlayer);

        return speakerRoot;
    }

    private void ConfigureSpeakerAudioPlayer(AudioStreamPlayer3D player)
    {
        player.Bus = "Music";
        player.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
        player.UnitSize = SpeakerUnitSize;
        player.MaxDistance = SpeakerMaxDistance;
        player.PanningStrength = SpeakerPanningStrength;
        player.DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled;
        player.MaxPolyphony = 1;
        player.VolumeDb = EffectiveMusicVolumeDb;
        player.AttenuationFilterCutoffHz = 5000.0f;
        player.AttenuationFilterDb = -12.0f;
    }

    private void ConfigureSpeakerSFXPlayer(AudioStreamPlayer3D sfxPlayer)
    {
        sfxPlayer.Bus = "Intercom";
        sfxPlayer.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
        sfxPlayer.UnitSize = SpeakerVoiceUnitSize + 1.0f;
        sfxPlayer.MaxDistance = SpeakerVoiceMaxDistance + 5.0f;
        sfxPlayer.PanningStrength = SpeakerPanningStrength;
        sfxPlayer.DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled;
        sfxPlayer.MaxPolyphony = 2;
        sfxPlayer.VolumeDb = SpeakerTransitionSoundVolumeDb;
        sfxPlayer.AttenuationFilterCutoffHz = 5500.0f;
        sfxPlayer.AttenuationFilterDb = -10.0f;
    }

    private void ConfigureSpeakerVoicePlayer(AudioStreamPlayer3D voicePlayer)
    {
        voicePlayer.Bus = "Intercom";
        voicePlayer.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
        voicePlayer.UnitSize = SpeakerVoiceUnitSize;
        voicePlayer.MaxDistance = SpeakerVoiceMaxDistance;
        voicePlayer.PanningStrength = SpeakerPanningStrength;
        voicePlayer.DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled;
        voicePlayer.MaxPolyphony = 1;
        voicePlayer.VolumeDb = SpeakerVoiceVolumeDb;
        voicePlayer.AttenuationFilterCutoffHz = 6000.0f;
        voicePlayer.AttenuationFilterDb = -8.0f;
    }

    private void SetupSpeakerPlayers()
    {
        if (_ceilingSpeakers.Count == 0) return;

        foreach (var speaker in _ceilingSpeakers)
        {
            ConfigureSpeakerAudioPlayer(speaker);
        }

        foreach (var sfx in _ceilingSpeakerSFX)
        {
            ConfigureSpeakerSFXPlayer(sfx);
        }

        foreach (var voice in _ceilingSpeakerVoice)
        {
            ConfigureSpeakerVoicePlayer(voice);
        }

        _ceilingSpeakers[0].Finished += OnMusicTrackFinished;
    }

    private int _voicePlayToken = 0;
    private int _sfxPlayToken = 0;

    public Vector3 GetListenerPosition()
    {
        var viewport = GetViewport();
        var camera = viewport?.GetCamera3D();
        if (camera != null && GodotObject.IsInstanceValid(camera))
        {
            return camera.GlobalPosition;
        }

        var player = PlayerController.Instance;
        if (player != null && GodotObject.IsInstanceValid(player))
        {
            return player.GlobalPosition + new Vector3(0, 1.6f, 0);
        }

        return new Vector3(0, 1.7f, 0);
    }

    public void PlaySoundOnSpeakers(AudioStream sound, float volumeDb = float.NaN, bool duckMusic = false)
    {
        if (sound == null) return;

        float targetVol = float.IsNaN(volumeDb) ? SpeakerTransitionSoundVolumeDb : volumeDb;
        int currentToken = ++_sfxPlayToken;

        var targetList = (_ceilingSpeakerSFX.Count > 0) ? _ceilingSpeakerSFX : _ceilingSpeakers;

        if (UseCeilingSpeakers && targetList.Count > 0)
        {
            Vector3 listenerPos = GetListenerPosition();
            float minDistance = float.MaxValue;
            foreach (var sfx in targetList)
            {
                if (GodotObject.IsInstanceValid(sfx) && sfx.IsInsideTree())
                {
                    float d = sfx.GlobalPosition.DistanceTo(listenerPos);
                    if (d < minDistance) minDistance = d;
                }
            }

            foreach (var sfx in targetList)
            {
                if (GodotObject.IsInstanceValid(sfx) && sfx.IsInsideTree())
                {
                    sfx.VolumeDb = targetVol;
                    sfx.Stream = sound;

                    if (!EnableAcousticPropagationDelay || minDistance >= float.MaxValue)
                    {
                        sfx.Play();
                    }
                    else
                    {
                        float dist = sfx.GlobalPosition.DistanceTo(listenerPos);
                        float deltaDist = Mathf.Max(0f, dist - minDistance);
                        float delaySec = Mathf.Clamp(deltaDist / 343.0f, 0f, 0.10f);

                        if (delaySec <= 0.005f)
                        {
                            sfx.Play();
                        }
                        else
                        {
                            var timer = GetTree().CreateTimer(delaySec);
                            timer.Timeout += () =>
                            {
                                if (_sfxPlayToken == currentToken
                                    && GodotObject.IsInstanceValid(sfx)
                                    && sfx.IsInsideTree()
                                    && sfx.Stream == sound)
                                {
                                    sfx.Play();
                                }
                            };
                        }
                    }
                }
            }
        }
        else if (_audioPlayer != null && GodotObject.IsInstanceValid(_audioPlayer) && _audioPlayer.IsInsideTree())
        {
            _audioPlayer.VolumeDb = targetVol;
            _audioPlayer.Stream = sound;
            _audioPlayer.Play();
        }

        if (duckMusic)
        {
            DuckMusicForSound(sound);
        }
    }

    public void PlayVoiceOnSpeakers(AudioStream sound, float volumeDb = float.NaN, bool duckMusic = false)
    {
        if (sound == null) return;

        float targetVol = float.IsNaN(volumeDb) ? SpeakerVoiceVolumeDb : volumeDb;
        int currentToken = ++_voicePlayToken;

        if (UseCeilingSpeakers && _ceilingSpeakerVoice.Count > 0)
        {
            Vector3 listenerPos = GetListenerPosition();
            float minDistance = float.MaxValue;
            foreach (var voice in _ceilingSpeakerVoice)
            {
                if (GodotObject.IsInstanceValid(voice) && voice.IsInsideTree())
                {
                    float d = voice.GlobalPosition.DistanceTo(listenerPos);
                    if (d < minDistance) minDistance = d;
                }
            }

            foreach (var voice in _ceilingSpeakerVoice)
            {
                if (GodotObject.IsInstanceValid(voice) && voice.IsInsideTree())
                {
                    voice.VolumeDb = targetVol;
                    voice.Stream = sound;

                    if (!EnableAcousticPropagationDelay || minDistance >= float.MaxValue)
                    {
                        voice.Play();
                    }
                    else
                    {
                        float dist = voice.GlobalPosition.DistanceTo(listenerPos);
                        float deltaDist = Mathf.Max(0f, dist - minDistance);
                        // Speed of sound = 343 m/s; clamp arrival stagger up to 120ms
                        float delaySec = Mathf.Clamp(deltaDist / 343.0f, 0f, 0.12f);

                        if (delaySec <= 0.005f)
                        {
                            voice.Play();
                        }
                        else
                        {
                            var timer = GetTree().CreateTimer(delaySec);
                            timer.Timeout += () =>
                            {
                                if (_voicePlayToken == currentToken
                                    && GodotObject.IsInstanceValid(voice)
                                    && voice.IsInsideTree()
                                    && voice.Stream == sound)
                                {
                                    voice.Play();
                                }
                            };
                        }
                    }
                }
            }
        }
        else if (UseCeilingSpeakers && _ceilingSpeakerSFX.Count > 0)
        {
            // Fallback to SFX player if no dedicated voice player
            PlaySoundOnSpeakers(sound, targetVol, duckMusic);
            return;
        }
        else if (_audioPlayer != null && GodotObject.IsInstanceValid(_audioPlayer) && _audioPlayer.IsInsideTree())
        {
            _audioPlayer.VolumeDb = targetVol;
            _audioPlayer.Stream = sound;
            _audioPlayer.Play();
        }

        if (duckMusic)
        {
            DuckMusicForSound(sound);
        }
    }

    public void StopSpeakerVoice()
    {
        _voicePlayToken++;
        foreach (var voice in _ceilingSpeakerVoice)
        {
            if (GodotObject.IsInstanceValid(voice) && voice.Playing)
            {
                voice.Stop();
            }
        }
    }

    public void StopSpeakerSFX()
    {
        _sfxPlayToken++;
        foreach (var sfx in _ceilingSpeakerSFX)
        {
            if (GodotObject.IsInstanceValid(sfx) && sfx.Playing)
            {
                sfx.Stop();
            }
        }
    }

    public void DuckMusicForSound(AudioStream sound, float extraHoldTime = 0.25f)
    {
        if (sound == null) return;
        float soundLength = (float)sound.GetLength();
        if (soundLength <= 0.1f) soundLength = 3.0f;
        DuckMusic(soundLength + extraHoldTime);
    }

    public void DuckMusic(float duration)
    {
        _isMusicDucked = true;

        if (_duckTween != null && _duckTween.IsValid())
        {
            _duckTween.Kill();
        }

        _duckTween = CreateTween();
        _duckTween.SetParallel(true);

        if (_ceilingSpeakers.Count > 0)
        {
            foreach (var speaker in _ceilingSpeakers)
            {
                if (GodotObject.IsInstanceValid(speaker) && speaker.IsInsideTree())
                {
                    _duckTween.TweenProperty(speaker, "volume_db", DuckedMusicVolumeDb, MusicDuckFadeDuration);
                }
            }
        }
        if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer) && _musicPlayer.IsInsideTree())
        {
            _duckTween.TweenProperty(_musicPlayer, "volume_db", DuckedMusicVolumeDb, MusicDuckFadeDuration);
        }

        float holdDuration = Mathf.Max(0.01f, duration - MusicDuckFadeDuration);
        _duckTween.Chain().TweenInterval(holdDuration);
        _duckTween.Chain().TweenCallback(Callable.From(() =>
        {
            RestoreMusicVolume(MusicRestoreFadeDuration);
        }));
    }

    public void RestoreMusicVolume(float fadeDuration = 0.8f)
    {
        _isMusicDucked = false;

        if (_duckTween != null && _duckTween.IsValid())
        {
            _duckTween.Kill();
        }

        _duckTween = CreateTween();
        _duckTween.SetParallel(true);

        float targetVol = EffectiveMusicVolumeDb;

        if (_ceilingSpeakers.Count > 0)
        {
            foreach (var speaker in _ceilingSpeakers)
            {
                if (GodotObject.IsInstanceValid(speaker) && speaker.IsInsideTree())
                {
                    _duckTween.TweenProperty(speaker, "volume_db", targetVol, fadeDuration);
                }
            }
        }
        if (_musicPlayer != null && GodotObject.IsInstanceValid(_musicPlayer) && _musicPlayer.IsInsideTree())
        {
            _duckTween.TweenProperty(_musicPlayer, "volume_db", targetVol, fadeDuration);
        }
    }

    public void RestartGame()
    {
        if (!Multiplayer.IsServer()) return;
        GD.Print("[GameManager] Restarting Game match...");
        _roundWins.Clear();
        CurrentRound = 1;
        ResetMatchAccoladeStats();
        SyncRoundState();

        if (NetworkManager.Instance != null)
        {
            NetworkManager.Instance.RestartMatch();
        }
        else
        {
            GetTree().ChangeSceneToFile("res://Scenes/StoreInterior.tscn");
        }
    }

    public void SyncStateToPlayer(long peerId)
    {
        if (!Multiplayer.IsServer()) return;

        RpcId(peerId, nameof(RpcSyncState), (int)CurrentPhase, TimeRemaining, WinnerName, IsDraw);
        AmbientEventManager.Instance?.SyncStateToClient(peerId);
        ArenaZoneManager.Instance?.SyncStateToClient(peerId);
    }

    [Signal]
    public delegate void GamePhaseChangedEventHandler();

    [Signal]
    public delegate void GameOverDeclaredEventHandler(string winnerName, bool isDraw);

    #region Manager's Special Drop System
    public void SpawnManagersSpecialDrop()
    {
        if (!Multiplayer.IsServer()) return;

        Vector3 dropPos = new Vector3(0, 0, 0);
        if (ArenaZoneManager.Instance != null && ArenaZoneManager.Instance.IsActive)
        {
            Vector3 center = ArenaZoneManager.Instance.CurrentCenter;
            float jitterX = (float)GD.RandRange(-6.0f, 6.0f);
            float jitterZ = (float)GD.RandRange(-6.0f, 6.0f);
            dropPos = new Vector3(center.X + jitterX, 0f, center.Z + jitterZ);
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncSpawnSpecialDrop), dropPos);
        }
        else
        {
            RpcSyncSpawnSpecialDrop(dropPos);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncSpawnSpecialDrop(Vector3 dropPos)
    {
        DespawnSpecialDrop();

        var drop = new ManagersSpecialDrop { Name = "ManagersSpecialDrop" };
        GetTree().CurrentScene.AddChild(drop);
        drop.GlobalPosition = dropPos;
        ManagerAnnouncer.Instance?.AnnounceSpecialDrop();
        GD.Print($"[GameManager] Spawned Manager's Special Drop at {dropPos}");
    }

    public void DespawnSpecialDrop()
    {
        Node existing = GetTree()?.CurrentScene?.FindChild("ManagersSpecialDrop", true, false);
        if (existing != null && GodotObject.IsInstanceValid(existing))
        {
            existing.QueueFree();
        }
    }
    #endregion

    #region Store Bounty System (Customer of the Month)
    public void CheckAndAssignBounty(PlayerController killer)
    {
        if (!Multiplayer.IsServer()) return;
        if (CurrentPhase != GamePhase.BattleRoyale) return;
        if (killer == null || !GodotObject.IsInstanceValid(killer)) return;

        // Trigger bounty if killer has 2+ kills and no active bounty exists
        if (killer.MatchKills >= 2 && ActiveBountyPlayer == null)
        {
            ActiveBountyPlayer = killer;
            if (Multiplayer.HasMultiplayerPeer())
            {
                Rpc(nameof(RpcSyncBountyTarget), killer.GetPath(), 50);
            }
            else
            {
                RpcSyncBountyTarget(killer.GetPath(), 50);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncBountyTarget(NodePath playerPath, int bountyAmount)
    {
        Node node = !playerPath.IsEmpty ? GetNodeOrNull(playerPath) : null;
        if (node is PlayerController target)
        {
            ActiveBountyPlayer = target;
            target.SetBountyTarget(true, bountyAmount);
            ManagerAnnouncer.Instance?.AnnounceBounty(target.PlayerName, bountyAmount);
            GamePhaseHUD.Instance?.ShowBountyNotification(target.PlayerName, bountyAmount);
            GD.Print($"[Bounty] Customer of the Month bounty placed on {target.PlayerName} (${bountyAmount})!");
        }
    }

    public void OnBountyClaimed(PlayerController killer, PlayerController victim)
    {
        if (!Multiplayer.IsServer()) return;
        if (victim == null || victim != ActiveBountyPlayer) return;

        ActiveBountyPlayer = null;
        string killerName = killer != null ? killer.PlayerName : "A Shopper";
        string victimName = victim.PlayerName;

        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(RpcSyncBountyClaimed), killerName, victimName, 75);
        }
        else
        {
            RpcSyncBountyClaimed(killerName, victimName, 75);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncBountyClaimed(string killerName, string victimName, int reward)
    {
        ActiveBountyPlayer = null;
        ManagerAnnouncer.Instance?.Announce(
            $"Bounty claimed by {killerName}! That's a ${reward} bonus credited to your account!",
            ManagerEmotion.Greedy,
            "res://Sounds/henderson_bounty_claimed_01.wav",
            5.0f,
            priority: 4
        );
        GamePhaseHUD.Instance?.ShowBountyClaimedNotification(killerName, victimName, reward);
        GD.Print($"[Bounty] {killerName} claimed the bounty on {victimName} (+${reward})!");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    private void RpcSyncShoppingHalfway()
    {
        ManagerAnnouncer.Instance?.AnnounceShoppingHalfway();
        GD.Print("[GameManager] Shopping phase halfway announcement triggered.");
    }
    #endregion
}