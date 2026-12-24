using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    /// <summary>Pantallas de la sala hechas con el kit de interfaz (piezas del propio juego).</summary>
    public sealed partial class Mp
    {
        KitScreen entryScreen;
        KitButton entryInvite, entryCreate, entryJoin, entryPaste;
        KitInput entryCode;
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

        // ------------------------------------------------------------ crear o unirse

        void BuildEntryScreen()
        {
            if (entryScreen) return;
            var s = KitScreen.Create("Multijugador Entrada", "multijugador");
            var col = s.Column;
            Line(col, Kit.TextKind.Info, "Carreras simultáneas con tus amigos de Steam, hasta " + MaxPlayers + " pilotos.", 1000f, 40f);
            KitScreen.Space(col, 20f);
            entryInvite = KitButton.Create(col, "unirse a la invitación", () => { AcceptPendingInvite(); });
            entryCreate = KitButton.Create(col, "crear sala", CreateLobby);
            KitScreen.Space(col, 20f);
            Line(col, Kit.TextKind.Info, "¿Te han pasado un código? Escríbelo aquí:", 1000f, 40f);
            entryCode = KitInput.Create(col, "código de sala", 16, code => JoinByCode(code));
            entryCode.Filter = c =>
            {
                c = char.ToUpperInvariant(c);
                return c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' ? c : '\0';
            };
            entryJoin = KitButton.Create(col, "unirse con el código", () => JoinByCode(entryCode.Text));
            entryPaste = KitButton.Create(col, "pegar código", () =>
                entryCode.Text = (GUIUtility.systemCopyBuffer ?? "").Trim().ToUpperInvariant());
            KitScreen.Space(col, 20f);
            entryStatus = Line(col, Kit.TextKind.Info, "", 1000f, 80f);
            s.Pushed = () => { Error = null; entryNavKey = null; };
            entryScreen = s;
        }

        void TickEntryScreen()
        {
            if (!entryScreen || !entryScreen.InStack) return;
            bool invite = PendingInviteLobby != CSteamID.Nil;
            entryInvite.gameObject.SetActive(invite);
            if (invite) entryInvite.Text = "unirse a la sala de " + Trim(SteamFriends.GetFriendPersonaName(PendingInviteFrom), 24);
            bool can = SteamReady && !Busy;
            entryInvite.SetEnabled(can);
            entryCreate.SetEnabled(can);
            entryJoin.SetEnabled(can && !string.IsNullOrEmpty(entryCode.Text));
            entryPaste.SetEnabled(can);
            entryCode.Field.interactable = can;

            entryStatus.text = !SteamReady ? "Steam no está disponible. Este mod necesita la versión de Steam del juego."
                             : !string.IsNullOrEmpty(Error) ? Error
                             : Status ?? "También puedes aceptar una invitación desde Steam.";

            // Navegación: se rehace solo cuando cambia lo que se puede seleccionar.
            string key = invite + "|" + can + "|" + entryJoin.interactable;
            if (key == entryNavKey) return;
            entryNavKey = key;
            KitScreen.LinkVertical(new Selectable[] { entryInvite, entryCreate, entryCode.Field, entryJoin, entryPaste });
        }

        /// <summary>Abre la pantalla de entrada (o pasa a ella si ya hay otra del mod abierta).</summary>
        void ShowEntryScreen()
        {
            BuildEntryScreen();
            if (entryScreen.IsTop) return;
            entryScreen.Push(PendingInviteLobby != CSteamID.Nil ? entryInvite.gameObject : entryCreate.gameObject);
        }

        // ------------------------------------------------------------ sala

        KitScreen roomScreen;
        Text roomCode, roomPlayersHeader, roomFriendsHeader, roomStatus;
        KitSelector roomCollisions;
        KitList roomPlayers, roomFriends;
        KitButton roomStart, roomInviteSteam, roomCopy, roomAddBot, roomClearBots, roomLeave;
        readonly List<CSteamID> roomPlayerIds = new List<CSteamID>();
        readonly List<CSteamID> roomFriendIds = new List<CSteamID>();
        string roomNavKey;
        float nextRoomRefresh;

        internal bool RoomScreenOpen => roomScreen && roomScreen.IsTop;
        internal bool ModScreenOpen => EntryScreenOpen || RoomScreenOpen || confirm.IsOpen;

        void BuildRoomScreen()
        {
            if (roomScreen) return;
            var s = KitScreen.Create("Multijugador Sala", "sala");
            var col = s.Column;
            const float leftW = 700f;

            roomCode = Line(col, Kit.TextKind.Header, "", leftW, 40f);
            roomCollisions = KitSelector.Create(col, "colisiones", new[] { "sí", "no" }, 0, i => Collisions = i == 0);
            KitScreen.Space(col, 20f);
            roomPlayersHeader = Line(col, Kit.TextKind.Header, "", leftW, 40f);
            roomPlayers = KitList.Create(col, "Pilotos", leftW, MaxPlayers);
            KitScreen.Space(col, 10f);
            roomStatus = Line(col, Kit.TextKind.Info, "", leftW, 60f);
            KitScreen.Space(col, 10f);
            roomStart = KitButton.Create(col, "empezar carrera", HostBeginSetup);
            roomInviteSteam = KitButton.Create(col, "invitar desde steam", OpenSteamInviteOverlay);
            roomCopy = KitButton.Create(col, "copiar código", () =>
            {
                GUIUtility.systemCopyBuffer = Code;
                copiedUntil = Time.realtimeSinceStartup + 2f;
            });
            roomAddBot = KitButton.Create(col, "añadir piloto de prueba", AddBot);
            roomClearBots = KitButton.Create(col, "quitar pilotos de prueba", ClearBots);
            roomLeave = KitButton.Create(col, "salir de la sala", () =>
                confirm.Ask("¿salir de la sala?", "salir", LeaveLobby));

            // Columna derecha: amigos.
            var right = KitScreen.Section(s.transform, "Columna amigos", 640f, 800f, false);
            right.anchorMin = right.anchorMax = new Vector2(0f, 0.5f);
            right.pivot = new Vector2(0f, 1f);
            right.anchoredPosition = new Vector2(145f + leftW + 80f, 290f);
            roomFriendsHeader = Line(right, Kit.TextKind.Header, "amigos conectados", 640f, 40f);
            roomFriends = KitList.Create(right, "Amigos", 640f, 16);
            roomFriends.SetEmptyText("No hay amigos conectados en Steam.");

            s.Pushed = () => { Error = null; roomNavKey = null; nextRoomRefresh = 0f; ForceFriendsRefresh(); };
            roomScreen = s;
        }

        void ShowRoomScreen()
        {
            BuildRoomScreen();
            if (roomScreen.IsTop) return;
            roomScreen.Push(IsHost ? roomStart.gameObject : roomInviteSteam.gameObject);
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

            roomCode.text = "código de sala   " + Code;
            roomCollisions.SetIndex(Collisions ? 0 : 1);
            roomCollisions.ReadOnly = !host;
            roomCollisions.interactable = host;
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
                row.SetWidths(0f, 300f, 210f, 120f, 0f);
                bool here = inRoom.Contains(f.Id.m_SteamID);
                bool invited = Invited.Contains(f.Id.m_SteamID);
                string where = f.PlayingThisGame ? "en art of rally" : f.InOtherGame ? "en otro juego" : "en línea";
                string action = here ? "en la sala" : invited ? "reenviar" : full ? "sala llena" : "invitar";
                row.Set(null, f.Name, where, action);
                row.interactable = !here && !full;
                var id = f.Id;
                row.Submitted = () => Invite(id);
                roomFriendIds.Add(id);
            }

            // Estado y acciones
            roomStatus.text = !string.IsNullOrEmpty(Error) ? Error
                : host ? (members.Count < 2 ? "Invita al menos a un piloto para empezar." : "Cuando estéis todos, empieza la carrera: tú eliges el tramo.")
                : GuestHostChoosing ? "El anfitrión está eligiendo el tramo…"
                : Plan != null ? "Tramo elegido: " + Plan.StageName + ". ¡Elige coche!"
                : "Esperando a que el anfitrión empiece la carrera…";
            roomStart.gameObject.SetActive(host);
            roomStart.SetEnabled(members.Count >= 2);
            roomCopy.Text = now < copiedUntil ? "¡copiado!" : "copiar código";
            bool bots = BotsAllowed;
            roomAddBot.gameObject.SetActive(bots);
            roomClearBots.gameObject.SetActive(bots);
            roomAddBot.SetEnabled(!full);
            roomClearBots.SetEnabled(BotCount > 0);

            // Navegación: izquierda (ajustes, pilotos, botones) y derecha (amigos).
            var left = new List<Selectable> { roomCollisions };
            for (int i = 0; i < members.Count; i++) left.Add(roomPlayers.Rows[i]);
            left.AddRange(new Selectable[] { roomStart, roomInviteSteam, roomCopy, roomAddBot, roomClearBots, roomLeave });
            var rightCol = new List<Selectable>();
            for (int i = 0; i < Friends.Count; i++) rightCol.Add(roomFriends.Rows[i]);
            var key = new System.Text.StringBuilder();
            foreach (var x in left) key.Append(x.gameObject.activeInHierarchy && x.IsInteractable() ? '1' : '0');
            key.Append('|');
            foreach (var x in rightCol) key.Append(x.gameObject.activeInHierarchy && x.IsInteractable() ? '1' : '0');
            if (key.ToString() == roomNavKey) return;
            roomNavKey = key.ToString();
            KitScreen.LinkVertical(left);
            KitScreen.LinkVertical(rightCol);
            KitScreen.LinkColumns(left, rightCol);
        }
    }
}
