using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    public sealed partial class Mp
    {
        internal bool WaitingForStart;
        string codeInput = "";
        Vector2 friendsScroll, playersScroll;
        float copiedUntil;
        bool blockingBack;

        // ------------------------------------------------------------ estilos

        static class S
        {
            public static bool Ready;
            public static Font Font;
            public static GUIStyle Window, Title, Subtitle, Label, Muted, Small, Button, ButtonAccent, ButtonDanger,
                ButtonSmall, Field, Row, Code, Badge, Big, HudBox, HudRow, HudRowMe, Tag, Toggle,
                LabelLine, MutedLine, SmallLine, OkLine, TagHost, TagMe;
            public static Color Accent = new Color32(0xE8, 0xB0, 0x4B, 0xFF);
            public static Color Text = new Color32(0xF2, 0xF2, 0xF0, 0xFF);
            public static Color MutedC = new Color32(0xA3, 0xA7, 0xAE, 0xFF);
            public static Color Ok = new Color32(0x7C, 0xC7, 0x7A, 0xFF);

            static Texture2D Tex(Color c)
            {
                var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                t.SetPixel(0, 0, c); t.Apply();
                return t;
            }

            static GUIStyle Btn(Color normal, Color hover, Color active, Color text, int size)
            {
                var s = new GUIStyle(GUI.skin.button)
                {
                    font = Font, fontSize = size, alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(18, 18, 10, 10), margin = new RectOffset(4, 4, 4, 4),
                    border = new RectOffset(0, 0, 0, 0),
                };
                s.normal.background = Tex(normal); s.normal.textColor = text;
                s.hover.background = Tex(hover); s.hover.textColor = text;
                s.active.background = Tex(active); s.active.textColor = Color.black;
                s.focused.background = Tex(hover); s.focused.textColor = text;
                s.onNormal = s.normal; s.onHover = s.hover; s.onActive = s.active;
                return s;
            }

            static GUIStyle Lbl(int size, Color c, FontStyle fs = FontStyle.Normal, TextAnchor a = TextAnchor.MiddleLeft)
            {
                var s = new GUIStyle(GUI.skin.label) { font = Font, fontSize = size, fontStyle = fs, alignment = a, wordWrap = true, richText = true };
                s.normal.textColor = c;
                return s;
            }

            static GUIStyle Line(GUIStyle s) => new GUIStyle(s) { wordWrap = false, richText = false, clipping = TextClipping.Clip };

            public static void Build()
            {
                if (Ready && Font == MenuFont) return;
                Font = MenuFont;
                Window = new GUIStyle(GUI.skin.box) { padding = new RectOffset(36, 36, 28, 28), border = new RectOffset(0, 0, 0, 0) };
                Window.normal.background = Tex(new Color(0.07f, 0.075f, 0.085f, 0.95f));
                Title = Lbl(44, Text, FontStyle.Normal);
                Subtitle = Lbl(22, MutedC);
                Label = Lbl(24, Text);
                Muted = Lbl(20, MutedC);
                Small = Lbl(18, MutedC);
                Big = Lbl(64, Text, FontStyle.Normal, TextAnchor.MiddleCenter);
                Code = Lbl(40, Accent, FontStyle.Bold);
                Badge = new GUIStyle(Lbl(20, Text)) { padding = new RectOffset(14, 14, 8, 8) };
                Badge.normal.background = Tex(new Color(0.07f, 0.075f, 0.085f, 0.88f));
                Button = Btn(new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.18f), Accent, Text, 24);
                ButtonAccent = Btn(new Color(Accent.r, Accent.g, Accent.b, 0.85f), Accent, Color.white, Color.black, 26);
                ButtonAccent.normal.textColor = ButtonAccent.hover.textColor = new Color(0.08f, 0.08f, 0.08f);
                ButtonDanger = Btn(new Color(0.85f, 0.3f, 0.28f, 0.25f), new Color(0.85f, 0.3f, 0.28f, 0.6f), new Color(0.95f, 0.4f, 0.35f), Text, 20);
                ButtonSmall = Btn(new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.2f), Accent, Text, 20);
                ButtonSmall.padding = new RectOffset(12, 12, 6, 6);
                ButtonDanger.padding = ButtonSmall.padding;
                Toggle = Btn(new Color(1, 1, 1, 0.08f), new Color(1, 1, 1, 0.18f), Accent, Text, 22);
                Field = new GUIStyle(GUI.skin.textField) { font = Font, fontSize = 30, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(12, 12, 8, 8) };
                Field.normal.background = Field.focused.background = Field.hover.background = Tex(new Color(1, 1, 1, 0.1f));
                Field.normal.textColor = Field.focused.textColor = Field.hover.textColor = Text;
                Row = new GUIStyle { padding = new RectOffset(12, 8, 6, 6), margin = new RectOffset(0, 0, 2, 2) };
                Row.normal.background = Tex(new Color(1, 1, 1, 0.04f));
                HudBox = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 12, 12) };
                HudBox.normal.background = Tex(new Color(0.05f, 0.05f, 0.06f, 0.72f));
                HudRow = Lbl(22, Text); HudRow.wordWrap = false;
                HudRowMe = Lbl(22, Accent, FontStyle.Bold); HudRowMe.wordWrap = false;
                Tag = new GUIStyle(Lbl(18, Text, FontStyle.Normal, TextAnchor.MiddleCenter)) { wordWrap = false, padding = new RectOffset(8, 8, 3, 3) };
                Tag.normal.background = Tex(new Color(0.05f, 0.05f, 0.06f, 0.6f));
                // Variantes de una sola línea (sin salto de línea) para las listas
                LabelLine = Line(Label); MutedLine = Line(Muted); SmallLine = Line(Small);
                OkLine = Line(Small); OkLine.normal.textColor = Ok;
                TagHost = Line(Small); TagHost.normal.textColor = Accent;
                TagMe = Line(Small);
                Ready = true;
            }
        }

        static float Scale => Mathf.Max(0.5f, Screen.height / 1080f);
        static float VW => Screen.width / Scale;
        const float VH = 1080f;

        void OnGUI()
        {
            S.Build();
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            try
            {
                if (InMainMenuScene)
                {
                    bool open = LobbyWindowOpen;
                    if (open) DrawLobby();
                    else DrawMenuBadges();
                    // Mientras se escribe el código, que las teclas no activen "atrás" en el menú del juego.
                    bool typing = open && GUI.GetNameOfFocusedControl() == "mp_code";
                    if (typing != blockingBack && panels)
                    {
                        blockingBack = typing;
                        panels.SetBackButtonActive(!typing);
                    }
                }
                else if (RaceActive && Plan != null && ExistingEventManager() is StageSceneManager)
                {
                    DrawRaceHud();
                }
                DrawNotice();
            }
            finally { GUI.matrix = old; }
        }

        void DrawNotice()
        {
            string n = CurrentNotice;
            if (n == null) return;
            var size = S.Badge.CalcSize(new GUIContent(n));
            GUI.Label(new Rect((VW - size.x) / 2f, 40f, size.x, size.y), n, S.Badge);
        }

        // ---------------------------------------------------------- menú

        void DrawMenuBadges()
        {
            float y = 40f;
            if (PendingInviteLobby != CSteamID.Nil && !InRoom)
            {
                GUILayout.BeginArea(new Rect(VW - 520f, y, 480f, 150f), S.Window);
                GUILayout.Label(SteamFriends.GetFriendPersonaName(PendingInviteFrom) + " te invita a su sala", S.Label);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("unirse", S.ButtonAccent)) { AcceptPendingInvite(); OpenLobbyWindow(); }
                if (GUILayout.Button("ignorar", S.Button)) PendingInviteLobby = CSteamID.Nil;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                y += 160f;
            }
            if (InRoom && (OnMainPanel || IsHost && HostSettingUp || !IsHost))
            {
                string text = "Sala " + Code + "  ·  " + Members().Count + "/" + MaxPlayers + " pilotos";
                if (!IsHost && GuestHostChoosing) text += "  ·  el anfitrión elige tramo…";
                if (IsHost && HostSettingUp) text += "  ·  elige tramo y confirma";
                var size = S.Badge.CalcSize(new GUIContent(text));
                GUI.Label(new Rect(VW - size.x - 40f, y, size.x, size.y), text, S.Badge);
            }
        }

        void DrawLobby()
        {
            float w = Mathf.Min(1180f, VW - 80f), h = 760f;
            var area = new Rect((VW - w) / 2f, (VH - h) / 2f, w, h);
            GUILayout.BeginArea(area, S.Window);
            GUILayout.Label("multijugador", S.Title);
            GUILayout.Label("Carreras simultáneas con tus amigos de Steam (hasta " + MaxPlayers + " pilotos)", S.Subtitle);
            GUILayout.Space(16f);

            if (!SteamReady)
            {
                GUILayout.Label("Steam no está disponible. Este mod necesita la versión de Steam del juego.", S.Label);
            }
            else if (!InRoom) DrawNoRoom();
            else DrawRoom(w);

            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(Error)) GUILayout.Label("<color=#F08070>" + Error + "</color>", S.Label);
            else if (!string.IsNullOrEmpty(Status)) GUILayout.Label(Status, S.Muted);
            GUILayout.BeginHorizontal();
            if (InRoom && BotsAllowed)
            {
                GUI.enabled = Members().Count < MaxPlayers;
                if (GUILayout.Button("+ piloto de prueba", S.ButtonSmall, GUILayout.Width(260f))) AddBot();
                GUI.enabled = BotCount > 0;
                if (GUILayout.Button("quitar pruebas", S.ButtonSmall, GUILayout.Width(220f))) ClearBots();
                GUI.enabled = true;
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("volver  (esc)", S.Button, GUILayout.Width(220f))) CloseLobbyWindow();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void DrawNoRoom()
        {
            GUI.enabled = !Busy;
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(480f));
            GUILayout.Label("Crear una sala", S.Label);
            GUILayout.Label("Serás el anfitrión: invitas a tus amigos, eliges el tramo y das la salida.", S.Muted);
            GUILayout.Space(12f);
            if (GUILayout.Button("crear sala", S.ButtonAccent, GUILayout.Height(64f))) CreateLobby();
            GUILayout.EndVertical();

            GUILayout.Space(60f);

            GUILayout.BeginVertical();
            GUILayout.Label("Unirse a una sala", S.Label);
            GUILayout.Label("Escribe el código que te ha pasado el anfitrión.", S.Muted);
            GUILayout.Space(12f);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("mp_code");
            codeInput = GUILayout.TextField(codeInput ?? "", 16, S.Field, GUILayout.Height(64f), GUILayout.Width(300f)).ToUpperInvariant();
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                         && GUI.GetNameOfFocusedControl() == "mp_code";
            if (GUILayout.Button("unirse", S.ButtonAccent, GUILayout.Height(64f)) || enter) JoinByCode(codeInput);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("pegar del portapapeles", S.ButtonSmall, GUILayout.Width(300f)))
                codeInput = (GUIUtility.systemCopyBuffer ?? "").Trim().ToUpperInvariant();
            GUILayout.Label("También puedes aceptar una invitación de Steam.", S.Small);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        void DrawRoom(float width)
        {
            bool host = IsHost;
            var members = Members();

            // Código
            GUILayout.BeginHorizontal();
            GUILayout.Label("código de sala", S.Muted, GUILayout.Width(190f));
            GUILayout.Label(Code, S.Code, GUILayout.Width(260f));
            if (GUILayout.Button(Time.realtimeSinceStartup < copiedUntil ? "¡copiado!" : "copiar", S.ButtonSmall, GUILayout.Width(150f)))
            {
                GUIUtility.systemCopyBuffer = Code;
                copiedUntil = Time.realtimeSinceStartup + 2f;
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label("colisiones", S.Muted, GUILayout.Width(130f));
            if (host)
            {
                if (GUILayout.Button(Collisions ? "sí" : "no", S.Toggle, GUILayout.Width(90f))) Collisions = !Collisions;
            }
            else GUILayout.Label(Collisions ? "sí" : "no", S.Label, GUILayout.Width(90f));
            GUILayout.EndHorizontal();
            GUILayout.Space(14f);

            GUILayout.BeginHorizontal();

            // Columnas: ancho útil de cada fila dentro de la lista (barra de desplazamiento y márgenes)
            float colW = (width - 72f - 40f) / 2f;
            float rowInner = colW - 24f - S.Row.padding.horizontal;

            // Pilotos
            GUILayout.BeginVertical(GUILayout.Width(colW));
            GUILayout.Label("pilotos  " + members.Count + "/" + MaxPlayers, S.Label);
            playersScroll = GUILayout.BeginScrollView(playersScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(330f));
            var owner = Owner;
            foreach (var m in members)
            {
                string tag = m == owner ? "anfitrión" : null;
                string me = m == Me ? "(tú)" : null;
                string status = null;
                bool kick = false;
                if (m != Me && Peers.TryGetValue(m.m_SteamID, out var peer))
                {
                    status = Time.realtimeSinceStartup - peer.LastSeen < 4f ? PhaseText(peer.Phase) : "conectando…";
                    kick = host;
                }

                float right = 0f;
                if (status != null) right += Width(status, S.SmallLine) + 12f;
                if (kick) right += 120f + 8f;
                float tags = (tag != null ? Width(tag, S.TagHost) + 10f : 0f) + (me != null ? Width(me, S.TagMe) + 10f : 0f);

                GUILayout.BeginHorizontal(S.Row, GUILayout.MinHeight(48f));
                GUILayout.Label(Fit(NameOf(m), S.LabelLine, rowInner - right - tags), S.LabelLine);
                if (tag != null) GUILayout.Label(tag, S.TagHost);
                if (me != null) GUILayout.Label(me, S.TagMe);
                GUILayout.FlexibleSpace();
                if (status != null) GUILayout.Label(status, S.SmallLine);
                if (kick && GUILayout.Button("expulsar", S.ButtonDanger, GUILayout.Width(120f))) Kick(m);
                GUILayout.EndHorizontal();
            }
            foreach (ulong inv in Invited)
            {
                const string pending = "invitado…";
                GUILayout.BeginHorizontal(S.Row, GUILayout.MinHeight(40f));
                GUILayout.Label(Fit(SteamFriends.GetFriendPersonaName(new CSteamID(inv)), S.MutedLine,
                    rowInner - Width(pending, S.SmallLine) - 12f), S.MutedLine);
                GUILayout.FlexibleSpace();
                GUILayout.Label(pending, S.SmallLine);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(40f);

            // Amigos
            GUILayout.BeginVertical(GUILayout.Width(colW));
            GUILayout.BeginHorizontal();
            GUILayout.Label("amigos conectados", S.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("actualizar", S.ButtonSmall)) ForceFriendsRefresh();
            GUILayout.EndHorizontal();
            friendsScroll = GUILayout.BeginScrollView(friendsScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(330f));
            if (Friends.Count == 0) GUILayout.Label("No hay amigos conectados en Steam.", S.Muted);
            var inRoom = new HashSet<ulong>();
            foreach (var m in members) inRoom.Add(m.m_SteamID);
            bool full = members.Count >= MaxPlayers;
            foreach (var f in Friends)
            {
                bool here = inRoom.Contains(f.Id.m_SteamID);
                float right = here ? Width("en la sala", S.SmallLine) + 12f : 120f + 8f;
                string where = f.PlayingThisGame ? "jugando a art of rally" : f.InOtherGame ? "en otro juego" : "en línea";

                GUILayout.BeginHorizontal(S.Row, GUILayout.MinHeight(48f));
                GUILayout.BeginVertical();
                GUILayout.Label(Fit(f.Name, S.LabelLine, rowInner - right), S.LabelLine);
                GUILayout.Label(Fit(where, S.SmallLine, rowInner - right), f.PlayingThisGame ? S.OkLine : S.SmallLine);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (here) GUILayout.Label("en la sala", S.SmallLine);
                else if (Invited.Contains(f.Id.m_SteamID))
                {
                    if (GUILayout.Button("reenviar", S.ButtonSmall, GUILayout.Width(120f))) Invite(f.Id);
                }
                else
                {
                    GUI.enabled = !full;
                    if (GUILayout.Button("invitar", S.ButtonSmall, GUILayout.Width(120f))) Invite(f.Id);
                    GUI.enabled = true;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.Space(10f);

            // Acciones
            GUILayout.BeginHorizontal();
            if (host)
            {
                GUI.enabled = members.Count >= 2;
                if (GUILayout.Button(members.Count >= 2 ? "empezar carrera" : "empezar carrera (mín. 2 pilotos)", S.ButtonAccent, GUILayout.Height(60f), GUILayout.Width(460f)))
                    HostBeginSetup();
                GUI.enabled = true;
                GUILayout.FlexibleSpace();
            }
            else
            {
                string wait = GuestHostChoosing ? "El anfitrión está eligiendo el tramo…" :
                              Plan != null ? "Tramo elegido: " + Plan.StageName + ". ¡Elige coche!" :
                              "Esperando a que el anfitrión empiece la carrera…";
                // Ocupa el hueco disponible y salta de línea si no cabe (sin altura fija)
                GUILayout.Label(wait, S.Label, GUILayout.MinHeight(60f), GUILayout.ExpandWidth(true));
                GUILayout.Space(20f);
            }
            if (GUILayout.Button("salir de la sala", S.ButtonDanger, GUILayout.Height(60f), GUILayout.Width(240f))) LeaveLobby();
            GUILayout.EndHorizontal();
        }

        /// <summary>Ancho de un texto de una línea.</summary>
        static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

        /// <summary>Acorta el texto con "…" para que quepa en el ancho dado.</summary>
        static string Fit(string text, GUIStyle style, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "?";
            maxWidth = Mathf.Max(40f, maxWidth);
            if (Width(text, style) <= maxWidth) return text;
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Width(text.Substring(0, mid) + "…", style) <= maxWidth) lo = mid; else hi = mid - 1;
            }
            return text.Substring(0, Mathf.Max(1, lo)).TrimEnd() + "…";
        }

        static string PhaseText(Phase p)
        {
            switch (p)
            {
                case Phase.Menu: return "en el menú";
                case Phase.Setup: return "eligiendo tramo";
                case Phase.Garage: return "en el garaje";
                case Phase.Loading: return "cargando";
                case Phase.PreStage: return "en la salida";
                case Phase.Ready: return "listo";
                case Phase.Racing: return "en carrera";
                case Phase.Finished: return "en meta";
                case Phase.Dnf: return "abandono";
            }
            return "";
        }

        // ---------------------------------------------------------- carrera

        void DrawRaceHud()
        {
            var em = ExistingEventManager();
            if (InRoom) DrawNameTags(em);

            // Clasificación
            var standings = Standings();
            if (standings.Count > 0 && InRoom)
            {
                float rowH = 32f;
                float h = 24f + 40f + standings.Count * rowH;
                GUILayout.BeginArea(new Rect(32f, 220f, 420f, h), S.HudBox);
                string header = Plan.Collisions ? "carrera" : "carrera · sin colisiones";
                GUILayout.Label(header, S.Small);
                int pos = 1;
                foreach (var s in standings)
                {
                    bool me = s.id == Me;
                    string right;
                    if (s.phase == Phase.Finished) right = FormatTime(s.ms);
                    else if (s.phase == Phase.Dnf) right = "abandono";
                    else if (s.phase >= Phase.Racing) right = Mathf.RoundToInt(s.progress * 100f) + " %";
                    else right = PhaseText(s.phase);
                    GUILayout.BeginHorizontal(GUILayout.Height(rowH));
                    GUILayout.Label(pos + ".  " + Trim(s.name, 18), me ? S.HudRowMe : S.HudRow);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(right, me ? S.HudRowMe : S.HudRow);
                    GUILayout.EndHorizontal();
                    pos++;
                }
                GUILayout.EndArea();
            }

            // Espera de salida
            if (WaitingForStart && InRoom)
            {
                CountReady(out int ready, out int total);
                float w = 760f, h = IsHost ? 230f : 170f;
                GUILayout.BeginArea(new Rect((VW - w) / 2f, VH * 0.62f, w, h), S.Window);
                if (GoReceived)
                {
                    GUILayout.Label("¡preparados!", S.Big);
                }
                else
                {
                    GUILayout.Label("esperando a los pilotos  " + ready + "/" + total, new GUIStyle(S.Title) { alignment = TextAnchor.MiddleCenter, fontSize = 36 });
                    var pending = new List<string>();
                    foreach (var id in Participants())
                        if (IsComing(id) && PhaseOf(id) < Phase.Ready) pending.Add(NameOf(id) + " (" + PhaseText(PhaseOf(id)) + ")");
                    GUILayout.Label(pending.Count > 0 ? "Faltan: " + string.Join(", ", pending) : "Todos listos", new GUIStyle(S.Muted) { alignment = TextAnchor.MiddleCenter });
                    if (IsHost)
                    {
                        GUILayout.Space(8f);
                        GUILayout.BeginHorizontal();
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("dar la salida ya", S.ButtonAccent, GUILayout.Width(320f))) ForceGo();
                        GUILayout.FlexibleSpace();
                        GUILayout.EndHorizontal();
                    }
                }
                GUILayout.EndArea();
            }

            // Resultado final
            if ((LocalPhase == Phase.Finished || LocalPhase == Phase.Dnf) && InRoom && standings.Count > 1)
            {
                int myPos = standings.FindIndex(s => s.id == Me) + 1;
                string text = LocalPhase == Phase.Dnf ? "abandono" : Ordinal(myPos) + " de " + standings.Count;
                GUI.Label(new Rect(0f, 120f, VW, 80f), text, S.Big);
            }
        }

        void DrawNameTags(EventManager em)
        {
            var cam = Camera.main;
            if (!cam || Event.current.type != EventType.Repaint) return;
            var local = em?.playerManager?.PlayerObject;
            foreach (var p in Peers.Values)
            {
                if (p.Car == null || !p.Car.Root) continue;
                Vector3 world = p.Car.Position + Vector3.up * 2.2f;
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f) continue;
                float dist = local ? Vector3.Distance(local.transform.position, p.Car.Position) : 0f;
                if (dist > 400f) continue;
                var c = new GUIContent(Trim(p.Name, 16));
                var size = S.Tag.CalcSize(c);
                float x = sp.x / Scale, y = (Screen.height - sp.y) / Scale;
                GUI.Label(new Rect(x - size.x / 2f, y - size.y, size.x, size.y), c, S.Tag);
            }
        }

        static string Trim(string s, int max) => string.IsNullOrEmpty(s) ? "?" : s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        static string FormatTime(int ms)
        {
            if (ms < 0) return "--:--.---";
            int m = ms / 60000, s = ms / 1000 % 60, r = ms % 1000;
            return $"{m}:{s:00}.{r:000}";
        }

        static string Ordinal(int n) => n + "º";
    }
}
