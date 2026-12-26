using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    internal sealed class Peer
    {
        public CSteamID Id;
        public string Name = "?";
        public Phase Phase;
        public int RaceId;
        public string CarPrefab = "";
        public string LiveryName = "";
        public string LiveryPath = "";
        public int LiveryType;
        public float LastSeen = -100f;
        public float Rtt = 0.1f;
        public float Progress;
        public int FinishMs = -1;
        public int Version;
        public int Areas = -1;          // países que tiene (bit = AreaManager.Areas); -1 = aún no se sabe
        public bool GarageReady;        // ha marcado «listo» en el garaje
        public readonly List<Snapshot> Buffer = new List<Snapshot>();
        public float ClockOffset = float.NaN; // localNow - remoteTime (mínimo observado)
        public RemoteCar Car;
    }

    internal struct FriendEntry
    {
        public CSteamID Id;
        public string Name;
        public bool PlayingThisGame;
        public bool InOtherGame;
        public CSteamID Lobby;     // sala de art of rally en la que está (Nil si ninguna)
    }

    /// <summary>Sala de Steam + mensajería P2P. Las de crossplay (Mp.Cross) se desvían desde aquí.</summary>
    public sealed partial class Mp
    {
        internal const int MaxPlayers = 6;
        const string DataKey = "aormp";
        const string CollisionKey = "col";
        internal const string MembersKey = "n";     // pilotos en la sala (lo publica el anfitrión)
        internal const string RaceKey = "carrera";  // "1" mientras hay una carrera en marcha
        const int Channel = 0;

        internal CSteamID Lobby = CSteamID.Nil;
        internal readonly Dictionary<ulong, Peer> Peers = new Dictionary<ulong, Peer>();
        internal readonly List<FriendEntry> Friends = new List<FriendEntry>();
        internal readonly HashSet<ulong> Invited = new HashSet<ulong>();
        readonly HashSet<ulong> kicked = new HashSet<ulong>();

        internal bool SteamReady;
        internal bool Busy;            // creando / uniéndose
        internal string Status;        // mensaje de estado para la interfaz
        internal string Error;
        internal CSteamID PendingInviteLobby = CSteamID.Nil;
        internal CSteamID PendingInviteFrom = CSteamID.Nil;

        Callback<LobbyChatUpdate_t> cbChatUpdate;
        Callback<LobbyDataUpdate_t> cbDataUpdate;
        Callback<GameLobbyJoinRequested_t> cbJoinRequested;
        Callback<LobbyInvite_t> cbInvite;
        Callback<P2PSessionRequest_t> cbSessionRequest;
        Callback<P2PSessionConnectFail_t> cbConnectFail;
        CallResult<LobbyCreated_t> crCreated;
        CallResult<LobbyEnter_t> crEnter;

        readonly byte[] recvBuffer = new byte[4096];
        float nextFriendsRefresh, nextPing, nextHeartbeat;

        internal bool InRoom => crossIn || Lobby.IsValid() && Lobby != CSteamID.Nil;
        internal CSteamID Me => crossIn ? crossMe : SteamReady ? SteamUser.GetSteamID() : CSteamID.Nil;
        internal CSteamID Owner => crossIn ? crossHost : InRoom ? SteamMatchmaking.GetLobbyOwner(Lobby) : CSteamID.Nil;
        internal bool IsHost => InRoom && Owner == Me;

        internal bool Collisions
        {
            get
            {
                if (!InRoom || crossIn) return localCollisions;
                string v = SteamMatchmaking.GetLobbyData(Lobby, CollisionKey);
                return v != "0";
            }
            set
            {
                localCollisions = value;
                if (IsHost && !crossIn) SteamMatchmaking.SetLobbyData(Lobby, CollisionKey, value ? "1" : "0");
            }
        }
        bool localCollisions = true;

        bool steamMissing;      // esta versión del juego no lleva Steam: no se vuelve a intentar

        /// <summary>
        /// Aparte de ConnectSteam: si el juego no lleva Steam (la versión de Epic), el fallo salta al
        /// entrar en ese método, antes que su «try». Sin Steam queda el crossplay.
        /// </summary>
        void InitSteam()
        {
            if (steamMissing) return;
            try { ConnectSteam(); }
            catch (Exception e) when (e is TypeLoadException || e is MissingMethodException || e is IOException || e is DllNotFoundException)
            {
                steamMissing = true;
                Plugin.Log.LogInfo("This game has no Steam (" + e.GetType().Name + "): only crossplay rooms.");
            }
        }

        void ConnectSteam()
        {
            try
            {
                if (!SteamManager.Initialized) return;
                cbChatUpdate = Callback<LobbyChatUpdate_t>.Create(OnChatUpdate);
                cbDataUpdate = Callback<LobbyDataUpdate_t>.Create(OnDataUpdate);
                cbJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
                cbInvite = Callback<LobbyInvite_t>.Create(OnInvite);
                cbSessionRequest = Callback<P2PSessionRequest_t>.Create(OnSessionRequest);
                cbConnectFail = Callback<P2PSessionConnectFail_t>.Create(OnConnectFail);
                crCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
                crEnter = CallResult<LobbyEnter_t>.Create(OnLobbyEnter);
                SteamReady = true;
                Plugin.Log.LogInfo("Steam ready.");

                // El juego se abrió desde una invitación: "+connect_lobby <id>"
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id))
                    {
                        Plugin.Log.LogInfo("Launched from a Steam invite.");
                        JoinLobby(new CSteamID(id));
                    }
                }
            }
            catch (Exception e)
            {
                SteamReady = false;
                Plugin.Log.LogError("Could not start Steam: " + e);
            }
        }

        // ------------------------------------------------------------------ sala

        internal void CreateLobby()
        {
            if (!SteamReady || Busy || InRoom) return;
            Busy = true; Error = null; Status = "Creando sala…";
            crCreated.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, MaxPlayers));
        }

        internal void JoinLobby(CSteamID lobby)
        {
            if (!SteamReady || Busy) return;
            if (InRoom)
            {
                if (lobby == Lobby) return;
                LeaveLobby();
            }
            SetCrossplay(false); // una invitación de Steam lleva a una sala de Steam
            Busy = true; Error = null; Status = "Entrando en la sala…";
            crEnter.Set(SteamMatchmaking.JoinLobby(lobby));
        }

        internal void LeaveLobby()
        {
            if (!InRoom) return;
            ClearBots();
            foreach (var p in Peers.Values)
            {
                p.Car?.Destroy();
                if (!crossIn) SteamNetworking.CloseP2PSessionWithUser(p.Id);
            }
            Peers.Clear();
            if (crossIn) DropCross();
            else
            {
                SteamMatchmaking.LeaveLobby(Lobby);
                Lobby = CSteamID.Nil;
            }
            Invited.Clear();
            kicked.Clear();
            OnLeftRoom();
            Status = null;
            Plugin.Log.LogInfo("You left the room.");
        }

        void OnLobbyCreated(LobbyCreated_t r, bool ioFailure)
        {
            Busy = false;
            if (ioFailure || r.m_eResult != EResult.k_EResultOK)
            {
                Error = "Steam no pudo crear la sala (" + r.m_eResult + ").";
                Status = null;
                return;
            }
            Lobby = new CSteamID(r.m_ulSteamIDLobby);
            SteamMatchmaking.SetLobbyData(Lobby, DataKey, Plugin.ProtocolVersion.ToString());
            SteamMatchmaking.SetLobbyData(Lobby, CollisionKey, localCollisions ? "1" : "0");
            SteamMatchmaking.SetLobbyData(Lobby, "name", SteamFriends.GetPersonaName());
            Status = null;
            RefreshMembers();
            nextFriendsRefresh = 0;
            Plugin.Log.LogInfo("Room created.");
        }

        void OnLobbyEnter(LobbyEnter_t r, bool ioFailure)
        {
            Busy = false;
            Status = null;
            var lobby = new CSteamID(r.m_ulSteamIDLobby);
            if (ioFailure || r.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                var resp = (EChatRoomEnterResponse)r.m_EChatRoomEnterResponse;
                Error = resp == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull ? "La sala está llena." :
                        resp == EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist ? "La sala no existe. Revisa el código." :
                        resp == EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned ? "No puedes entrar en esa sala." :
                        "No se pudo entrar en la sala (" + resp + ").";
                return;
            }
            if (Lobby == lobby) return; // ya estábamos (la creamos nosotros)
            string ver = SteamMatchmaking.GetLobbyData(lobby, DataKey);
            if (string.IsNullOrEmpty(ver))
            {
                SteamMatchmaking.LeaveLobby(lobby);
                Error = "Ese código no corresponde a una sala del mod multijugador.";
                return;
            }
            if (ver != Plugin.ProtocolVersion.ToString())
            {
                SteamMatchmaking.LeaveLobby(lobby);
                Error = "La sala usa otra versión del mod. Instalad todos la misma versión.";
                return;
            }
            Lobby = lobby;
            PendingInviteLobby = CSteamID.Nil;
            RefreshMembers();
            SendStateNow();
            Plugin.Log.LogInfo("You joined the room of " + NameOf(Owner) + ".");
            OnEnteredRoom();
        }

        void OnChatUpdate(LobbyChatUpdate_t u)
        {
            if (!InRoom || crossIn || u.m_ulSteamIDLobby != Lobby.m_SteamID) return;
            var who = new CSteamID(u.m_ulSteamIDUserChanged);
            var change = (EChatMemberStateChange)u.m_rgfChatMemberStateChange;
            if ((change & EChatMemberStateChange.k_EChatMemberStateChangeEntered) != 0)
            {
                Invited.Remove(who.m_SteamID);
                if (IsHost && kicked.Contains(who.m_SteamID)) Send(who, Packet.Build(Msg.Kick, null), true);
            }
            RefreshMembers();
            SendStateNow();
        }

        void OnDataUpdate(LobbyDataUpdate_t u) { }

        void OnJoinRequested(GameLobbyJoinRequested_t r)
        {
            // El jugador ha aceptado una invitación desde Steam con el juego abierto.
            Plugin.Log.LogInfo("Invite accepted from Steam.");
            JoinLobby(r.m_steamIDLobby);
        }

        void OnInvite(LobbyInvite_t r)
        {
            if (r.m_ulGameID != SteamUtils.GetAppID().m_AppId) return;
            if (InRoom && Lobby.m_SteamID == r.m_ulSteamIDLobby) return;
            PendingInviteLobby = new CSteamID(r.m_ulSteamIDLobby);
            PendingInviteFrom = new CSteamID(r.m_ulSteamIDUser);
        }

        internal void AcceptPendingInvite()
        {
            if (PendingInviteLobby == CSteamID.Nil) return;
            var l = PendingInviteLobby;
            PendingInviteLobby = CSteamID.Nil;
            JoinLobby(l);
        }

        void OnSessionRequest(P2PSessionRequest_t r)
        {
            if (InRoom && IsMember(r.m_steamIDRemote)) SteamNetworking.AcceptP2PSessionWithUser(r.m_steamIDRemote);
        }

        void OnConnectFail(P2PSessionConnectFail_t r)
        {
            Plugin.Log.LogWarning("P2P connection failure with a driver: " + (EP2PSessionError)r.m_eP2PSessionError);
        }

        internal bool IsMember(CSteamID id)
        {
            if (!InRoom || crossIn) return false;
            int n = SteamMatchmaking.GetNumLobbyMembers(Lobby);
            for (int i = 0; i < n; i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(Lobby, i) == id) return true;
            return false;
        }

        /// <summary>Miembros de la sala en orden (el anfitrión primero).</summary>
        internal List<CSteamID> Members()
        {
            var list = new List<CSteamID>();
            if (!InRoom) return list;
            if (crossIn) list.AddRange(crossMembers);
            else
            {
                var owner = Owner;
                list.Add(owner);
                int n = SteamMatchmaking.GetNumLobbyMembers(Lobby);
                for (int i = 0; i < n; i++)
                {
                    var m = SteamMatchmaking.GetLobbyMemberByIndex(Lobby, i);
                    if (m != owner) list.Add(m);
                }
            }
            foreach (ulong b in bots.Keys) if (list.Count < MaxPlayers) list.Add(new CSteamID(b));
            return list;
        }

        void RefreshMembers()
        {
            if (!InRoom) return;
            var me = Me;
            var present = new HashSet<ulong>();
            foreach (var m in Members())
            {
                if (IsBot(m)) { present.Add(m.m_SteamID); continue; }
                if (m == me || !m.IsValid()) continue;
                present.Add(m.m_SteamID);
                if (!Peers.TryGetValue(m.m_SteamID, out var p))
                {
                    p = new Peer { Id = m };
                    Peers[m.m_SteamID] = p;
                }
                p.Name = crossIn ? CrossNameOf(m) : SteamFriends.GetFriendPersonaName(m);
            }
            var gone = new List<ulong>();
            foreach (var kv in Peers) if (!present.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var id in gone)
            {
                Peers[id].Car?.Destroy();
                if (!crossIn) SteamNetworking.CloseP2PSessionWithUser(Peers[id].Id);
                Peers.Remove(id);
            }
        }

        /// <summary>Países que tiene este jugador (Australia es un DLC), como máscara de bits.</summary>
        internal static int LocalAreas()
        {
            int mask = 0;
            try { foreach (var a in AreaManager.GetActiveAreas()) mask |= 1 << (int)a; }
            catch { mask = -1; }
            return mask;
        }

        /// <summary>Países que tienen todos los pilotos de la sala (los de prueba los tienen todos).</summary>
        internal int CommonAreas()
        {
            int mask = LocalAreas();
            foreach (var m in Members())
            {
                if (m == Me || IsBot(m)) continue;
                if (Peers.TryGetValue(m.m_SteamID, out var p) && p.Areas != -1) mask &= p.Areas;
            }
            return mask;
        }

        internal string NameOf(CSteamID id)
        {
            if (id == Me) return crossIn ? CrossNameOf(id) : SteamFriends.GetPersonaName();
            if (Peers.TryGetValue(id.m_SteamID, out var p)) return p.Name;
            if (crossIn) return CrossNameOf(id);
            return SteamFriends.GetFriendPersonaName(id);
        }

        internal void Kick(CSteamID id)
        {
            if (!IsHost || id == Me) return;
            if (RemoveBot(id)) return;
            if (crossIn) { cross.Kick(id.m_SteamID); return; }
            kicked.Add(id.m_SteamID);
            Send(id, Packet.Build(Msg.Kick, null), true);
            Plugin.Log.LogInfo("Driver kicked from the room.");
        }

        internal void Invite(CSteamID friend)
        {
            if (!InRoom) return;
            kicked.Remove(friend.m_SteamID);
            if (SteamMatchmaking.InviteUserToLobby(Lobby, friend)) Invited.Add(friend.m_SteamID);
            else Error = "Steam no pudo enviar la invitación.";
        }

        internal void OpenSteamInviteOverlay()
        {
            if (InRoom) SteamFriends.ActivateGameOverlayInviteDialog(Lobby);
        }

        void RefreshFriends()
        {
            Friends.Clear();
            var flags = EFriendFlags.k_EFriendFlagImmediate;
            int n = SteamFriends.GetFriendCount(flags);
            uint app = SteamUtils.GetAppID().m_AppId;
            for (int i = 0; i < n; i++)
            {
                var f = SteamFriends.GetFriendByIndex(i, flags);
                var state = SteamFriends.GetFriendPersonaState(f);
                if (state == EPersonaState.k_EPersonaStateOffline) continue;
                bool playing = SteamFriends.GetFriendGamePlayed(f, out FriendGameInfo_t info);
                bool thisGame = playing && info.m_gameID.AppID().m_AppId == app;
                var lobby = thisGame && info.m_steamIDLobby.IsValid() ? info.m_steamIDLobby : CSteamID.Nil;
                if (lobby != CSteamID.Nil) SteamMatchmaking.RequestLobbyData(lobby); // datos de la sala (versión, pilotos)
                Friends.Add(new FriendEntry
                {
                    Id = f,
                    Name = SteamFriends.GetFriendPersonaName(f),
                    PlayingThisGame = thisGame,
                    InOtherGame = playing && !thisGame,
                    Lobby = lobby,
                });
            }
            Friends.Sort((a, b) =>
            {
                if (a.PlayingThisGame != b.PlayingThisGame) return a.PlayingThisGame ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        // ------------------------------------------------------------- mensajes

        internal void Send(CSteamID to, byte[] data, bool reliable)
        {
            if (!InRoom || to == Me) return;
            if (IsBot(to)) return;
            if (crossIn) { cross.Send(to.m_SteamID, data, reliable); return; }
            SteamNetworking.SendP2PPacket(to, data, (uint)data.Length,
                reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliableNoDelay, Channel);
        }

        internal void Broadcast(byte[] data, bool reliable)
        {
            foreach (var p in Peers.Values) Send(p.Id, data, reliable);
        }

        void PumpNetwork()
        {
            if (!InRoom) return;
            if (crossIn) { PumpCross(); return; }
            while (SteamNetworking.IsP2PPacketAvailable(out uint size, Channel))
            {
                byte[] buf = size <= recvBuffer.Length ? recvBuffer : new byte[size];
                if (!SteamNetworking.ReadP2PPacket(buf, size, out uint read, out CSteamID from, Channel)) break;
                if (!Peers.TryGetValue(from.m_SteamID, out var peer))
                {
                    RefreshMembers();
                    if (!Peers.TryGetValue(from.m_SteamID, out peer)) continue; // no es de la sala
                }
                Read(peer, buf, (int)read);
            }
        }

        void Read(Peer from, byte[] data, int length)
        {
            try
            {
                using (var ms = new MemoryStream(data, 0, length))
                using (var r = new BinaryReader(ms, Encoding.UTF8))
                    Handle(from, (Msg)r.ReadByte(), r);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Invalid packet: " + e.Message);
            }
        }

        void Handle(Peer from, Msg type, BinaryReader r)
        {
            float now = Time.realtimeSinceStartup;
            from.LastSeen = now;
            bool fromHost = from.Id == Owner;
            switch (type)
            {
                case Msg.State:
                    from.Version = r.ReadInt32();
                    from.Phase = (Phase)r.ReadByte();
                    from.RaceId = r.ReadInt32();
                    from.CarPrefab = r.ReadString();
                    from.LiveryName = r.ReadString();
                    from.LiveryPath = r.ReadString();
                    from.LiveryType = r.ReadInt32();
                    from.FinishMs = r.ReadInt32();
                    from.Areas = r.ReadInt32();
                    from.GarageReady = r.ReadBoolean();
                    break;
                case Msg.Ping:
                    float t = r.ReadSingle();
                    Send(from.Id, Packet.Build(Msg.Pong, w => w.Write(t)), false);
                    break;
                case Msg.Pong:
                    float sent = r.ReadSingle();
                    float rtt = Mathf.Clamp(now - sent, 0f, 2f);
                    from.Rtt = Mathf.Lerp(from.Rtt, rtt, 0.3f);
                    break;
                case Msg.Kick:
                    if (!fromHost) break;
                    LeaveLobby();
                    Error = "El anfitrión te ha expulsado de la sala.";
                    break;
                case Msg.Setup:
                    if (fromHost) OnHostSetup(r.ReadInt32());
                    break;
                case Msg.Plan:
                    if (fromHost) OnPlan(RacePlan.Read(r));
                    break;
                case Msg.Cancel:
                    if (fromHost) OnCancel(r.ReadInt32());
                    break;
                case Msg.Conditions:
                    if (fromHost) OnConditions(RaceConditions.Read(r));
                    break;
                case Msg.Load:
                    if (fromHost) OnLoad(r.ReadInt32());
                    break;
                case Msg.RaceEnd:
                    if (fromHost) OnRaceEnd(r.ReadInt32(), r.ReadSingle(), from.Rtt);
                    break;
                case Msg.RaceInfo:
                    if (fromHost) OnRaceInfo(RacePlan.Read(r));
                    break;
                case Msg.Again:
                    if (fromHost) OnAgain(r.ReadInt32());
                    break;
                case Msg.RaceOver:
                    if (fromHost) OnRaceOver(r.ReadInt32());
                    break;
                case Msg.Countdown:
                    if (fromHost) OnCountdown(r.ReadInt32(), r.ReadSingle(), from.Rtt);
                    break;
                case Msg.Go:
                    if (fromHost) OnGo(r.ReadInt32(), r.ReadSingle(), from.Rtt);
                    break;
                case Msg.Snap:
                    {
                        int race = r.ReadInt32();
                        var phase = (Phase)r.ReadByte();
                        var s = Snapshot.Read(r);
                        if (race != from.RaceId) from.RaceId = race;
                        from.Phase = phase;
                        OnSnapshot(from, s, now);
                        break;
                    }
                case Msg.Finish:
                    {
                        int race = r.ReadInt32();
                        int ms = r.ReadInt32();
                        bool dnf = r.ReadBoolean();
                        if (Plan != null && race == Plan.RaceId)
                        {
                            from.FinishMs = dnf ? -1 : ms;
                            from.Phase = dnf ? Phase.Dnf : Phase.Finished;
                        }
                        break;
                    }
            }
        }

        string lastSentCar;

        internal void SendStateNow() => nextHeartbeat = 0;

        byte[] BuildState()
        {
            var car = LocalCar();
            string key = car.prefab + " " + RemoteCar.LiveryKeyOf(car.livery);
            if (car.prefab != null && key != lastSentCar)
            {
                lastSentCar = key;
                Plugin.Log.LogInfo("Your car: " + car.prefab + ", livery " + (car.livery == null ? "none" : car.livery.Type + " '" + car.livery.Name + "'")
                    + (car.livery != null && car.livery.Type == Livery.LiveryType.UGCDisk ? " (custom: the others will see the generic one)" : ""));
            }
            return Packet.Build(Msg.State, w =>
            {
                w.Write(Plugin.ProtocolVersion);
                w.Write((byte)LocalPhase);
                w.Write(Plan?.RaceId ?? 0);
                w.Write(car.prefab ?? "");
                w.Write(car.livery?.Name ?? "");
                w.Write(car.livery?.TexturePath ?? "");
                w.Write(car.livery != null ? (int)car.livery.Type : 0);
                w.Write(LocalFinishMs);
                w.Write(LocalAreas());
                w.Write(GarageReady);
            });
        }

        void TickNetwork(float now)
        {
            TickCross();
            if (!SteamReady && !crossIn) return;
            PumpNetwork();
            if (now >= nextFriendsRefresh && LobbyWindowOpen && !Crossplay && !crossIn)
            {
                nextFriendsRefresh = now + 3f;
                RefreshFriends();
            }
            if (!InRoom) return;
            if (now >= nextHeartbeat)
            {
                nextHeartbeat = now + 1f;
                RefreshMembers();
                Broadcast(BuildState(), true);
                if (IsHost && !crossIn) PublishLobbyInfo();
                // Mientras el anfitrión elige, se repiten las condiciones para quien acabe de entrar.
                if (IsHost && HostSettingUp) BroadcastConditions();
            }
            if (now >= nextPing)
            {
                nextPing = now + 1f;
                Broadcast(Packet.Build(Msg.Ping, w => w.Write(now)), false);
            }
        }

        string publishedInfo;

        /// <summary>El anfitrión publica en la sala cuántos pilotos hay y si están en carrera (lo ven los amigos).</summary>
        void PublishLobbyInfo()
        {
            string n = Members().Count.ToString(), race = RaceActive ? "1" : "0";
            string key = Lobby.m_SteamID + "|" + n + "|" + race; // incluye la sala: se republica al cambiar de sala
            if (publishedInfo == key) return;
            publishedInfo = key;
            SteamMatchmaking.SetLobbyData(Lobby, MembersKey, n);
            SteamMatchmaking.SetLobbyData(Lobby, RaceKey, race);
        }

        internal void ForceFriendsRefresh() => nextFriendsRefresh = 0;
    }
}
