using Godot;
using System.Collections.Generic;

public partial class NetworkManager : Node
{
    public static NetworkManager Instance { get; private set; }
    [Export] public PackedScene PlayerScene;

    private readonly Dictionary<long, (Vector3 pos, string name)> _spawnedPlayers = new();

    public override void _Ready()
    {
        Instance = this;
        if (PlayerScene == null)
        {
            PlayerScene = GD.Load<PackedScene>("res://Prefabs/player.tscn");
        }

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
    }

    private void OnConnectionFailed()
    {
        GD.PrintErr("[NetworkManager] Connection Failed to Host!");
    }

    private async void OnConnectedToServer()
    {
        GD.Print($"[NetworkManager] Connected to Host server! My Peer ID: {Multiplayer.GetUniqueId()}");
        
        ProceduralShelfFiller.ResetGlobalSpawnCounts();

        Node oldScene = GetTree().CurrentScene;
        Error err = GetTree().ChangeSceneToFile("res://Scenes/StoreInterior.tscn");
        if (err != Error.Ok)
        {
            GD.PrintErr($"[NetworkManager] Failed to change scene to StoreInterior: {err}");
            return;
        }

        // Wait until CurrentScene is actually the new StoreInterior instance and is fully ready in tree
        while (GetTree().CurrentScene == oldScene ||
               GetTree().CurrentScene == null || 
               GetTree().CurrentScene.SceneFilePath != "res://Scenes/StoreInterior.tscn" || 
               !GetTree().CurrentScene.IsInsideTree() || 
               !GetTree().CurrentScene.IsNodeReady())
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // Additional frames to ensure complete scene initialization
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        string myName = SteamManager.Instance?.GetPersonaName() ?? $"Player {Multiplayer.GetUniqueId()}";
        GD.Print($"[NetworkManager] Client loaded StoreInterior scene! Sending RpcClientReady to Host with name '{myName}'...");
        RpcId(1, nameof(RpcClientReady), myName);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private void RpcClientReady(string clientPlayerName)
    {
        long senderId = Multiplayer.GetRemoteSenderId();
        GD.Print($"[NetworkManager] Received RpcClientReady from Client Sender ID: {senderId} ('{clientPlayerName}')");

        if (!Multiplayer.IsServer()) return;

        // 1. Send all currently existing players (including Host) to the new client
        foreach (var kvp in _spawnedPlayers)
        {
            Node existingNode = GetTree().CurrentScene?.GetNodeOrNull(kvp.Key.ToString());
            Vector3 currentPos = (existingNode is CharacterBody3D cb) ? cb.GlobalPosition : kvp.Value.pos;
            string existingName = (existingNode is PlayerController pc && !string.IsNullOrEmpty(pc.PlayerName)) ? pc.PlayerName : kvp.Value.name;
            RpcId(senderId, nameof(RpcSpawnPlayer), kvp.Key, currentPos, existingName);
        }

        // 2. Determine spawn point for the new player
        Vector3 newPlayerSpawnPos = new Vector3(0, 2.5f, 0);
        Node3D spawnPointsNode = Utils.GetSpawnPoints(GetTree().CurrentScene);
        if (spawnPointsNode != null && spawnPointsNode.GetChildCount() > 0)
        {
            int count = spawnPointsNode.GetChildCount();
            int index = _spawnedPlayers.Count % count;
            Marker3D spawnPoint = spawnPointsNode.GetChild<Marker3D>(index);
            if (spawnPoint != null)
            {
                newPlayerSpawnPos = spawnPoint.GlobalPosition;
            }
        }

        // 3. Spawn the new player for EVERYONE (host + all connected clients including senderId)
        Rpc(nameof(RpcSpawnPlayer), senderId, newPlayerSpawnPos, clientPlayerName);

        // 4. Sync current Groomba state and smoke to new client
        Groomba groomba = GetTree().CurrentScene?.GetNodeOrNull<Groomba>("Groomba") ?? 
                          GetTree().CurrentScene?.GetNodeOrNull<Groomba>("WorldStuff/Groomba") ??
                          GetTree().CurrentScene?.GetNodeOrNull<Groomba>("RootEntities/Groomba");
        if (groomba != null)
        {
            groomba.RpcId(senderId, nameof(PatrolEnemy.RpcSyncPatrolState), (int)groomba.PatrolState);
            if (groomba.Health != null && groomba.Health.CurrentHealth <= groomba.Health.MaxHealth / 2)
            {
                groomba.RpcId(senderId, nameof(Groomba.RpcSetSmoke), true);
            }
        }

        // 4b. Sync PossessedCart (Cartsferatu) state to new client
        foreach (Node cartNode in GetTree().GetNodesInGroup("PossessedCarts"))
        {
            if (cartNode is PossessedCart cart && GodotObject.IsInstanceValid(cart))
            {
                cart.RpcId(senderId, "RpcSyncCartState", (int)cart.PatrolState);
            }
        }

        // 5. Sync match state to player
        GameManager.Instance?.SyncStateToPlayer(senderId);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
    public void RpcSpawnPlayer(long peerId, Vector3 spawnPosition, string playerName)
    {
        if (GetTree().CurrentScene == null)
        {
            GD.PrintErr($"[NetworkManager] Cannot spawn Player {peerId}: CurrentScene is null!");
            return;
        }

        Node existing = GetTree().CurrentScene.GetNodeOrNull(peerId.ToString());
        if (existing != null)
        {
            GD.Print($"[NetworkManager] Player {peerId} already exists in scene. Updating name and position.");
            if (existing is CharacterBody3D existingCb)
            {
                existingCb.GlobalPosition = spawnPosition;
                existingCb.Velocity = Vector3.Zero;
                if (existingCb is PlayerController existingPc)
                {
                    existingPc.PlayerName = playerName;
                    existingPc.SyncPosition = spawnPosition;
                }
            }
            return;
        }

        GD.Print($"[NetworkManager] ---> Spawning Player ID: {peerId} ('{playerName}') at {spawnPosition} (Local Peer: {Multiplayer.GetUniqueId()}) <---");
        CharacterBody3D player = (CharacterBody3D)PlayerScene.Instantiate();
        player.Name = peerId.ToString();
        player.SetMultiplayerAuthority((int)peerId);
        player.Position = spawnPosition;

        if (player is PlayerController pc)
        {
            pc.PlayerName = playerName;
            pc.SyncPosition = spawnPosition;
        }

        GetTree().CurrentScene.AddChild(player);
        player.GlobalPosition = spawnPosition;

        if (Multiplayer.IsServer())
        {
            _spawnedPlayers[peerId] = (spawnPosition, playerName);
        }

        GD.Print($"[NetworkManager] Added Player {peerId} to CurrentScene successfully!");
    }

    private void OnPeerDisconnected(long id)
    {
        GD.Print($"[NetworkManager] Peer Disconnected: {id}");
        if (Multiplayer.IsServer())
        {
            _spawnedPlayers.Remove(id);
        }
        Node player = GetTree().CurrentScene?.GetNodeOrNull(id.ToString());
        if (player != null)
        {
            player.QueueFree();
            GD.Print($"[NetworkManager] Removed Player node {id} on disconnect.");
        }
    }

    private void OnPeerConnected(long id)
    {
        GD.Print($"[NetworkManager] Peer Connected Event Fired! Peer ID: {id}. Waiting for RpcClientReady...");
    }

    public bool IsSoloPractice { get; private set; } = false;

    /// <summary>
    /// Starts Solo Practice mode using a local ENet server so the player can explore the store,
    /// practice weapons, battle Groomba and hazards, and test perks offline without requiring Steam.
    /// </summary>
    public void StartSoloPractice()
    {
        GD.Print("[NetworkManager] Starting Solo Practice mode (offline ENet server)...");
        IsSoloPractice = true;
        ENetMultiplayerPeer peer = new ENetMultiplayerPeer();
        Error err = peer.CreateServer(7000, 1);
        if (err != Error.Ok)
        {
            // Fallback to random dynamic port if 7000 is occupied
            err = peer.CreateServer(0, 1);
        }

        if (err == Error.Ok)
        {
            Multiplayer.MultiplayerPeer = peer;
            LoadLevel("res://Scenes/StoreInterior.tscn");
        }
        else
        {
            GD.PrintErr($"[NetworkManager] Failed to create solo practice peer: {err}");
        }
    }

    /// <summary>
    /// Hosts a local LAN match using ENetMultiplayerPeer on the specified port.
    /// </summary>
    public bool HostLocalLAN(int port = 7000, int maxClients = 4)
    {
        GD.Print($"[NetworkManager] Hosting Local LAN match on port {port}...");
        ENetMultiplayerPeer peer = new ENetMultiplayerPeer();
        Error err = peer.CreateServer(port, maxClients);
        if (err == Error.Ok)
        {
            Multiplayer.MultiplayerPeer = peer;
            LoadLevel("res://Scenes/StoreInterior.tscn");
            return true;
        }
        else
        {
            GD.PrintErr($"[NetworkManager] Failed to host Local LAN: {err}");
            return false;
        }
    }

    /// <summary>
    /// Joins a local LAN match using ENetMultiplayerPeer at the specified address and port.
    /// </summary>
    public bool JoinLocalLAN(string address = "127.0.0.1", int port = 7000)
    {
        GD.Print($"[NetworkManager] Joining Local LAN match at {address}:{port}...");
        ENetMultiplayerPeer peer = new ENetMultiplayerPeer();
        Error err = peer.CreateClient(address, port);
        if (err == Error.Ok)
        {
            Multiplayer.MultiplayerPeer = peer;
            return true;
        }
        else
        {
            GD.PrintErr($"[NetworkManager] Failed to join Local LAN: {err}");
            return false;
        }
    }

    public async void LoadLevel(string scenePath)
    {
        if (Multiplayer.IsServer())
        {
            ProceduralShelfFiller.ResetGlobalSpawnCounts();
            _spawnedPlayers.Clear();
            Node oldScene = GetTree().CurrentScene;
            GetTree().ChangeSceneToFile(scenePath);
            
            while (GetTree().CurrentScene == oldScene ||
                   GetTree().CurrentScene == null || 
                   GetTree().CurrentScene.SceneFilePath != scenePath || 
                   !GetTree().CurrentScene.IsInsideTree() || 
                   !GetTree().CurrentScene.IsNodeReady())
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Vector3 hostSpawnPos = new Vector3(0, 2.5f, 0);
            Node3D spawnPointsNode = Utils.GetSpawnPoints(GetTree().CurrentScene);
            if (spawnPointsNode != null && spawnPointsNode.GetChildCount() > 0)
            {
                Marker3D spawnPoint = spawnPointsNode.GetChild<Marker3D>(0);
                if (spawnPoint != null)
                {
                    hostSpawnPos = spawnPoint.GlobalPosition;
                }
            }

            string hostName = SteamManager.Instance?.GetPersonaName() ?? $"Player {Multiplayer.GetUniqueId()}";
            RpcSpawnPlayer(Multiplayer.GetUniqueId(), hostSpawnPos, hostName);
        }
    }

    public async void RestartMatch()
    {
        if (Multiplayer.IsServer())
        {
            GD.Print("[NetworkManager] Host initiating match restart...");
            int newMatchSeed = (int)GD.Randi();
            ProceduralShelfFiller.CurrentMatchSeed = newMatchSeed;
            ProceduralShelfFiller.ResetGlobalSpawnCounts();
            _spawnedPlayers.Clear();
            Node oldScene = GetTree().CurrentScene;
            GetTree().ChangeSceneToFile("res://Scenes/StoreInterior.tscn");

            while (GetTree().CurrentScene == oldScene || 
                   GetTree().CurrentScene == null || 
                   GetTree().CurrentScene.SceneFilePath != "res://Scenes/StoreInterior.tscn" || 
                   !GetTree().CurrentScene.IsInsideTree() || 
                   !GetTree().CurrentScene.IsNodeReady())
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Vector3 hostSpawnPos = new Vector3(0, 2.5f, 0);
            Node3D spawnPointsNode = Utils.GetSpawnPoints(GetTree().CurrentScene);
            if (spawnPointsNode != null && spawnPointsNode.GetChildCount() > 0)
            {
                Marker3D spawnPoint = spawnPointsNode.GetChild<Marker3D>(0);
                if (spawnPoint != null)
                {
                    hostSpawnPos = spawnPoint.GlobalPosition;
                }
            }

            string hostName = SteamManager.Instance?.GetPersonaName() ?? $"Player {Multiplayer.GetUniqueId()}";
            RpcSpawnPlayer(Multiplayer.GetUniqueId(), hostSpawnPos, hostName);

            if (Multiplayer.HasMultiplayerPeer())
            {
                Rpc(nameof(RpcClientRestartMatch), newMatchSeed);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
    private async void RpcClientRestartMatch(int matchSeed)
    {
        GD.Print($"[NetworkManager] Received RpcClientRestartMatch from Host with seed {matchSeed}! Reloading scene...");
        ProceduralShelfFiller.CurrentMatchSeed = matchSeed;
        ProceduralShelfFiller.ResetGlobalSpawnCounts();
        Node oldScene = GetTree().CurrentScene;
        Error err = GetTree().ChangeSceneToFile("res://Scenes/StoreInterior.tscn");
        if (err != Error.Ok)
        {
            GD.PrintErr($"[NetworkManager] Failed to change scene to StoreInterior on restart: {err}");
            return;
        }

        while (GetTree().CurrentScene == oldScene || 
               GetTree().CurrentScene == null || 
               GetTree().CurrentScene.SceneFilePath != "res://Scenes/StoreInterior.tscn" || 
               !GetTree().CurrentScene.IsInsideTree() || 
               !GetTree().CurrentScene.IsNodeReady())
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        string myName = SteamManager.Instance?.GetPersonaName() ?? $"Player {Multiplayer.GetUniqueId()}";
        GD.Print($"[NetworkManager] Client reloaded StoreInterior scene! Sending RpcClientReady to Host with name '{myName}'...");
        RpcId(1, nameof(RpcClientReady), myName);
    }

    public void ReturnToMainMenu()
    {
        // 1. Properly close the MultiplayerPeer before nulling it so native socket threads terminate
        if (Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer != null)
        {
            GD.Print("[NetworkManager] Closing active MultiplayerPeer on return to menu...");
            try
            {
                Multiplayer.MultiplayerPeer.Close();
            }
            catch (System.Exception ex)
            {
                GD.PrintErr($"[NetworkManager] Exception closing MultiplayerPeer: {ex.Message}");
            }
            Multiplayer.MultiplayerPeer = null;
        }

        // 2. Properly leave the Steam lobby and clear rich presence
        SteamManager.Instance?.LeaveCurrentLobby();

        // 3. Clear transient match player dictionary and match caches
        _spawnedPlayers.Clear();
        ProceduralShelfFiller.ResetGlobalSpawnCounts();
        PlayerController.GlobalDamageMultiplier = 1.0f;

        // 4. Ensure mouse cursor is visible and not captured
        Input.MouseMode = Input.MouseModeEnum.Visible;

        // 5. Change to MainMenu scene
        GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
    }
}
