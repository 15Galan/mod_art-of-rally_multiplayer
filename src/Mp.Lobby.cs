using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>Pantallas de la sala hechas con el kit de interfaz (piezas del propio juego).</summary>
    public sealed partial class Mp
    {
        KitScreen entryScreen;
        KitButton entryInvite, entryCreate;
        Text entryStatus;
        readonly KitConfirm confirm = new KitConfirm();
        string entryNavKey;

        internal bool EntryScreenOpen => entryScreen && entryScreen.IsTop;

        /// <summary>Texto de una línea (o varias) con ancho y alto fijos, alineado a la izquierda.</summary>
        static Text Line(Transform parent, Kit.TextKind kind, string text, float width, float height)
        {
            var t = Kit.Text(parent, kind, text);
            t.rectTransform.sizeDelta = new Vector2(width, height);
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ------------------------------------------------------------ crear o entrar

        Text entryIntro, entryRoomsHeader;
        KitSelector entryCrossplay;
        KitButton entryFind;
        KitList entryRooms;
        readonly List<FriendEntry> entryRoomList = new List<FriendEntry>();

        void BuildEntryScreen()
        {
            if (entryScreen) return;
            var s = KitScreen.Create("Multiplayer Entry", "multijugador");
            var col = s.Column;
            entryIntro = Line(col, Kit.TextKind.Info, "", 1000f, 40f);
            KitScreen.Space(col, 20f);
            entryCrossplay = KitSelector.Create(col, "crossplay", new[] { "no", "sí" }, Crossplay ? 1 : 0, i => SetCrossplay(i == 1));
            entryInvite = KitButton.Create(col, "unirse a la invitación", () => { AcceptPendingInvite(); });
            entryCreate = KitButton.Create(col, "crear sala", CreateRoom);
            // Con crossplay se entra con el ID de la sala; sin él, por las salas de los amigos de Steam.
            entryFind = KitButton.Create(col, "entrar en una sala", ShowCodeScreen);
            KitScreen.Space(col, 30f);
            entryRoomsHeader = Line(col, Kit.TextKind.Header, "salas de tus amigos", 700f, 40f);
            entryRooms = KitList.Create(col, "Rooms", 700f, 8);
            entryRooms.SetEmptyText("Ninguno de tus amigos tiene una sala abierta ahora mismo.");
            KitScreen.Space(col, 20f);
            entryStatus = Line(col, Kit.TextKind.Info, "", 1000f, 80f);
            s.Pushed = () => { Error = null; entryNavKey = null; ForceFriendsRefresh(); };
            entryScreen = s;
        }

        void TickEntryScreen()
        {
            if (!entryScreen || !entryScreen.InStack) return;
            bool invite = PendingInviteLobby != CSteamID.Nil;
            entryInvite.gameObject.SetActive(invite);
            if (invite) entryInvite.Text = "unirse a la sala de " + Trim(SteamFriends.GetFriendPersonaName(PendingInviteFrom), 24);
            bool can = SteamReady && !Busy;
            bool on = Crossplay;
            entryInvite.SetEnabled(can);
            entryCreate.SetEnabled(on ? !Busy : can);
            entryFind.SetEnabled(!Busy);
            entryCrossplay.ReadOnly = Busy;
            if (entryCrossplay.Index != (on ? 1 : 0)) entryCrossplay.SetIndex(on ? 1 : 0);
            entryIntro.text = on ? "Carreras entre Steam y Epic Games en la misma red de ZeroTier, hasta " + MaxPlayers + " pilotos."
                                 : "Carreras simultáneas con tus amigos de Steam, hasta " + MaxPlayers + " pilotos.";
            entryFind.gameObject.SetActive(on);
            entryRoomsHeader.gameObject.SetActive(!on);
            entryRooms.gameObject.SetActive(!on);

            // Salas de amigos (solo las del mod; Steam informa de la sala de cada amigo).
            entryRoomList.Clear();
            foreach (var f in Friends)
                if (f.Lobby != CSteamID.Nil && !string.IsNullOrEmpty(SteamMatchmaking.GetLobbyData(f.Lobby, DataKey)))
                    entryRoomList.Add(f);
            entryRooms.Resize(entryRoomList.Count, true);
            for (int i = 0; i < entryRoomList.Count; i++)
            {
                var f = entryRoomList[i];
                var row = entryRooms.Rows[i];
                row.SetWidths(0f, 330f, 200f, 120f, 0f);
                bool sameVersion = SteamMatchmaking.GetLobbyData(f.Lobby, DataKey) == Plugin.ProtocolVersion.ToString();
                int.TryParse(SteamMatchmaking.GetLobbyData(f.Lobby, MembersKey), out int n);
                bool racing = SteamMatchmaking.GetLobbyData(f.Lobby, RaceKey) == "1";
                bool full = n >= MaxPlayers;
                string detail = (n > 0 ? n + "/" + MaxPlayers + " pilotos" : "sala") + (racing ? " · en carrera" : "");
                string action = !sameVersion ? "otra versión" : full ? "llena" : "entrar";
                row.Set(null, f.Name, detail, action);
                row.interactable = can && sameVersion && !full;
                var lobby = f.Lobby;
                row.Submitted = () => JoinLobby(lobby);
            }

            entryStatus.text = !SteamReady && !on ? "Steam no está disponible: activa el crossplay para jugar sin él."
                             : !string.IsNullOrEmpty(Error) ? Error
                             : Status ?? "";

            // Navegación: se rehace solo cuando cambia lo que se puede seleccionar.
            var items = new List<Selectable> { entryCrossplay, entryInvite, entryCreate, entryFind };
            for (int i = 0; i < entryRoomList.Count; i++) items.Add(entryRooms.Rows[i]);
            var key = new System.Text.StringBuilder();
            foreach (var x in items) key.Append(x.gameObject.activeInHierarchy && x.interactable ? '1' : '0');
            entryScreen.Panel.FirstSelected = EntryFirst;
            if (key.ToString() == entryNavKey) return;
            entryNavKey = key.ToString();
            KitScreen.LinkVertical(items);
        }

        /// <summary>Abre la pantalla de entrada (o pasa a ella si ya hay otra del mod abierta).</summary>
        void ShowEntryScreen()
        {
            BuildEntryScreen();
            if (entryScreen.IsTop) return;
            entryScreen.Push(EntryFirst);
        }

        GameObject EntryFirst => PendingInviteLobby != CSteamID.Nil ? entryInvite.gameObject : entryCreate.gameObject;

        // ------------------------------------------------------------ ID de la sala (crossplay)

        KitScreen codeScreen;
        KitCode codeDigits;
        Text codeStatus;

        internal bool CodeScreenOpen => codeScreen && codeScreen.IsTop;

        void ShowCodeScreen()
        {
            if (!codeScreen)
            {
                var s = KitScreen.Create("Multiplayer Room ID", "ID de la sala");
                KitScreen.Space(s.Column, 20f);
                codeDigits = KitCode.Create(s.Column, 4, JoinCrossRoom);
                KitScreen.Space(s.Column, 40f);
                codeStatus = Line(s.Column, Kit.TextKind.Info, "", 1000f, 80f);
                s.Pushed = () => { Error = null; codeDigits.Clear(); };
                s.Popped = CancelCross; // «atrás» durante la búsqueda la cancela
                codeScreen = s;
            }
            codeScreen.Push(codeDigits.gameObject);
        }

        void TickCodeScreen()
        {
            if (!CodeScreenOpen) return;
            codeDigits.Locked = Busy;
            codeStatus.text = !string.IsNullOrEmpty(Error) ? Error
                            : Status ?? "Teclea el ID que te ha pasado el anfitrión. Con el mando: cruceta y aceptar.";
        }

        // ------------------------------------------------------------ sala

        KitScreen roomScreen;
        Text roomPlayersHeader, roomFriendsHeader, roomStatus;
        Text roomCrossNote;
        Text liveHeader, liveSub, liveNote;
        readonly List<KitRow> liveRows = new List<KitRow>();
        KitList roomPlayers, roomFriends;
        KitButton roomStart, roomConditions, roomInviteSteam, roomAddBot, roomClearBots, roomLeave;
        readonly List<CSteamID> roomPlayerIds = new List<CSteamID>();
        readonly List<CSteamID> roomFriendIds = new List<CSteamID>();
        string roomNavKey;
        float nextRoomRefresh;

        internal bool RoomScreenOpen => roomScreen && roomScreen.IsTop;
        internal bool ModScreenOpen => EntryScreenOpen || CodeScreenOpen || RoomScreenOpen || ConditionsScreenOpen || GarageScreenOpen || confirm.IsOpen;

        void BuildRoomScreen()
        {
            if (roomScreen) return;
            var s = KitScreen.Create("Multiplayer Room", "sala");
            var col = s.Column;
            const float leftW = 700f;

            roomPlayersHeader = Line(col, Kit.TextKind.Header, "", leftW, 40f);
            roomPlayers = KitList.Create(col, "Drivers", leftW, MaxPlayers);
            KitScreen.Space(col, 10f);
            roomStatus = Line(col, Kit.TextKind.Info, "", leftW, 60f);
            KitScreen.Space(col, 10f);
            roomStart = KitButton.Create(col, "empezar carrera", HostBeginSetup);
            roomConditions = KitButton.Create(col, "ver condiciones", ShowConditionsScreen);
            roomInviteSteam = KitButton.Create(col, "invitar desde steam", OpenSteamInviteOverlay);
            roomAddBot = KitButton.Create(col, "añadir piloto de prueba", AddBot);
            roomClearBots = KitButton.Create(col, "quitar pilotos de prueba", ClearBots);
            roomLeave = KitButton.Create(col, "salir de la sala", () =>
                confirm.Ask("¿salir de la sala?", "salir", LeaveLobby));

            // Columna derecha: amigos.
            var right = KitScreen.Section(s.transform, "Friends column", 640f, 800f, false);
            right.anchorMin = right.anchorMax = new Vector2(0f, 0.5f);
            right.pivot = new Vector2(0f, 1f);
            right.anchoredPosition = new Vector2(145f + leftW + 80f, 290f);
            roomFriendsHeader = Line(right, Kit.TextKind.Header, "amigos conectados", 640f, 40f);
            roomFriends = KitList.Create(right, "Friends", 640f, 16);
            roomFriends.SetEmptyText("No hay amigos conectados en Steam.");
            // En las de crossplay, el ID de la sala en lugar de los amigos.
            roomCrossNote = Line(right, Kit.TextKind.Info, "", 640f, 160f);
            roomCrossNote.alignment = TextAnchor.UpperLeft;

            // En su lugar, mientras haya una carrera en marcha en la que no estás: su clasificación.
            liveHeader = Line(right, Kit.TextKind.Header, "carrera en marcha", 640f, 40f);
            liveSub = Line(right, Kit.TextKind.Info, "", 640f, 36f);
            liveRows.Clear();
            for (int i = 0; i < MaxPlayers; i++)
            {
                var row = KitRow.Create(right, false);
                row.SetWidths(50f, 280f, 170f, 140f, 0f);
                liveRows.Add(row);
            }
            KitScreen.Space(right, 10f);
            liveNote = Line(right, Kit.TextKind.Info, "Entrarás en la siguiente carrera.", 640f, 40f);

            s.Pushed = () => { Error = null; roomNavKey = null; nextRoomRefresh = 0f; ForceFriendsRefresh(); };
            roomScreen = s;
        }

        void ShowRoomScreen()
        {
            BuildRoomScreen();
            if (roomScreen.IsTop) return;
            roomScreen.Push(IsHost ? roomStart.gameObject : crossIn ? roomLeave.gameObject : roomInviteSteam.gameObject);
        }

        void TickRoomScreen(float now)
        {
            if (!roomScreen || !roomScreen.InStack || !InRoom) return;
            if (now < nextRoomRefresh) return;
            nextRoomRefresh = now + 0.2f;
            bool host = IsHost;
            var members = Members();
            var owner = Owner;
            var me = Me;

            // El anfitrión sabe que es la suya; los invitados ven de quién es en el título.
            roomScreen.Title.text = host ? "sala" : "sala de " + Trim(NameOf(owner), 24);
            roomPlayersHeader.text = "pilotos   " + members.Count + "/" + MaxPlayers;

            // Pilotos
            roomPlayerIds.Clear();
            roomPlayerIds.AddRange(members);
            roomPlayers.Resize(members.Count, true);
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var row = roomPlayers.Rows[i];
                row.SetWidths(50f, 340f, 200f, 100f, 0f);
                string state, ping = null;
                if (m == me) state = m == owner ? "anfitrión · tú" : "tú";
                else if (Peers.TryGetValue(m.m_SteamID, out var p))
                {
                    bool signal = now - p.LastSeen < 4f;
                    state = m == owner ? "anfitrión" : signal ? PhaseText(p.Phase) : "conectando…";
                    if (signal && !IsBot(m)) ping = Mathf.RoundToInt(p.Rtt * 1000f) + " ms";
                }
                else state = m == owner ? "anfitrión" : "conectando…";
                row.Highlight = m == me;
                row.Set((i + 1).ToString(), NameOf(m), state, ping);
                row.interactable = host && m != me;
                var target = m;
                row.Submitted = () => confirm.Ask("¿expulsar a " + Trim(NameOf(target), 24) + "?", "expulsar", () => Kick(target));
            }

            // Amigos
            var inRoom = new HashSet<ulong>();
            foreach (var m in members) inRoom.Add(m.m_SteamID);
            bool full = members.Count >= MaxPlayers;
            roomFriendIds.Clear();
            roomFriends.Resize(Friends.Count, true);
            for (int i = 0; i < Friends.Count; i++)
            {
                var f = Friends[i];
                var row = roomFriends.Rows[i];
                row.SetWidths(0f, 280f, 200f, 150f, 0f);
                bool here = inRoom.Contains(f.Id.m_SteamID);
                bool invited = Invited.Contains(f.Id.m_SteamID);
                string where = f.PlayingThisGame ? "en art of rally" : f.InOtherGame ? "en otro juego" : "en línea";
                // Con la sala llena no se puede invitar: la acción queda vacía (un «sala llena» parecería
                // que es la sala del amigo la que está llena).
                string action = here ? "en la sala" : full ? null : invited ? "reenviar" : "invitar";
                row.Set(null, f.Name, where, action);
                row.interactable = !here && !full;
                var id = f.Id;
                row.Submitted = () => Invite(id);
                roomFriendIds.Add(id);
            }

            roomFriendsHeader.text = crossIn ? "ID de la sala   " + CrossCode : "amigos conectados";
            if (crossIn)
                roomCrossNote.text = "Pásaselo a los demás. En «multijugador», con el crossplay activado, entran con este ID."
                    + " Todos tenéis que estar en la misma red de ZeroTier." + (ZeroTierWarning != null ? "\n\n" + ZeroTierWarning : "");
            RefreshLiveRace();

            // Estado y acciones
            roomStatus.text = !string.IsNullOrEmpty(Error) ? Error
                : host ? (members.Count < 2 ? (crossIn ? "Pasa el ID de la sala a los demás para empezar." : "Invita al menos a un piloto para empezar.") : "Cuando estéis todos, empieza la carrera: tú eliges el tramo.")
                : GuestHostChoosing ? "El anfitrión está eligiendo el tramo…"
                : LiveRace != null ? "Hay una carrera en marcha: mira cómo va a la derecha."
                : Plan != null ? ((Plan.Secret & RacePlan.SecretStage) != 0 ? "Tramo sorpresa: se desvela al cargar. ¡Elige coche!" : "Tramo elegido: " + Plan.StageName + ". ¡Elige coche!")
                : "Esperando a que el anfitrión empiece la carrera…";
            roomStart.gameObject.SetActive(host);
            roomStart.SetEnabled(members.Count >= 2);
            roomConditions.gameObject.SetActive(!host && GuestHostChoosing);
            roomInviteSteam.gameObject.SetActive(!crossIn);
            bool bots = BotsAllowed;
            roomAddBot.gameObject.SetActive(bots);
            roomClearBots.gameObject.SetActive(bots);
            roomAddBot.SetEnabled(!full);
            roomClearBots.SetEnabled(BotCount > 0);

            // Navegación: izquierda (ajustes, pilotos, botones) y derecha (amigos).
            var left = new List<Selectable>();
            for (int i = 0; i < members.Count; i++) left.Add(roomPlayers.Rows[i]);
            left.AddRange(new Selectable[] { roomStart, roomConditions, roomInviteSteam, roomAddBot, roomClearBots, roomLeave });
            var rightCol = new List<Selectable>();
            for (int i = 0; i < Friends.Count; i++) rightCol.Add(roomFriends.Rows[i]);
            var key = new System.Text.StringBuilder();
            foreach (var x in left) key.Append(x.gameObject.activeInHierarchy && x.interactable ? '1' : '0');
            key.Append('|');
            foreach (var x in rightCol) key.Append(x.gameObject.activeInHierarchy && x.interactable ? '1' : '0');
            if (key.ToString() == roomNavKey) return;
            roomNavKey = key.ToString();
            KitScreen.LinkVertical(left);
            KitScreen.LinkVertical(rightCol);
            KitScreen.LinkColumns(left, rightCol);
        }
    }
}
