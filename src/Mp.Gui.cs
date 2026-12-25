using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    public sealed partial class Mp
    {
        internal bool WaitingForStart;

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
                    if (!ModScreenOpen) DrawMenuBadges();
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
                string text = "Sala de " + Trim(NameOf(Owner), 20) + "  ·  " + Members().Count + "/" + MaxPlayers + " pilotos";
                if (!IsHost && GuestHostChoosing) text += "  ·  el anfitrión elige tramo…";
                if (IsHost && HostSettingUp) text += "  ·  elige tramo y confirma";
                var size = S.Badge.CalcSize(new GUIContent(text));
                GUI.Label(new Rect(VW - size.x - 40f, y, size.x, size.y), text, S.Badge);
            }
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

        GUIStyle hudBox, hudTitle, hudSub, hudOk, hudRow, hudRowMe;

        /// <summary>
        /// Un único panel compacto en el borde derecho: espera de salida,
        /// clasificación en directo y resultado final. Así no tapa la interfaz del juego.
        /// </summary>
        void DrawRaceHud()
        {
            if (!InRoom) return;
            var em = ExistingEventManager();
            // Los nombres sobre los coches solo con la carrera en marcha: antes de la salida, en la
            // pausa o en los resultados se solaparían con los menús del juego.
            if (em != null && em.status == EventStatusEnums.EventStatus.UNDERWAY) DrawNameTags(em);

            var standings = Standings();
            if (standings.Count == 0) return;

            if (hudTitle == null || hudTitle.font != S.Font)
            {
                // Tamaños discretos: el panel acompaña, no compite con la interfaz del juego.
                hudBox = new GUIStyle(S.HudBox) { padding = new RectOffset(12, 12, 8, 8) };
                hudTitle = new GUIStyle(S.HudRow) { fontSize = 19 };
                hudTitle.normal.textColor = S.Accent;
                hudSub = new GUIStyle(S.HudRow) { fontSize = 14 };
                hudSub.normal.textColor = S.MutedC;
                hudRow = new GUIStyle(S.HudRow) { fontSize = 16 };
                hudRowMe = new GUIStyle(S.HudRowMe) { fontSize = 16 };
                hudOk = new GUIStyle(hudRow);
                hudOk.normal.textColor = S.Ok;
            }

            bool waiting = WaitingForStart && !GoReceived;
            bool finished = LocalPhase == Phase.Finished || LocalPhase == Phase.Dnf;
            string title;
            if (waiting)
            {
                CountReady(out int ready, out int total);
                title = "esperando a los pilotos  " + ready + "/" + total;
            }
            else if (WaitingForStart) title = "¡preparados!";
            else if (finished && standings.Count > 1)
            {
                int myPos = standings.FindIndex(s => s.id == Me) + 1;
                title = LocalPhase == Phase.Dnf ? "abandono" : "terminas " + Ordinal(myPos) + " de " + standings.Count;
            }
            else title = "carrera";
            string sub = Plan.Collisions ? null : "sin colisiones";
            bool button = waiting && IsHost;

            const float rowH = 22f, width = 290f;
            float h = hudBox.padding.vertical + 28f + (sub != null ? 18f : 0f) + standings.Count * rowH + (button ? 46f : 0f);
            // A la derecha y centrado en vertical: arriba a la derecha está el cronómetro del juego
            // y arriba a la izquierda, sus menús.
            GUILayout.BeginArea(new Rect(VW - width - 24f, (VH - h) * 0.5f, width, h), hudBox);
            GUILayout.Label(title, hudTitle);
            if (sub != null) GUILayout.Label(sub, hudSub);

            int pos = 1;
            foreach (var s in standings)
            {
                bool me = s.id == Me;
                var style = me ? hudRowMe : hudRow;
                string right;
                var rightStyle = style;
                if (s.phase == Phase.Finished) right = FormatTime(s.ms);
                else if (s.phase == Phase.Dnf) right = "abandono";
                else if (s.phase >= Phase.Racing) right = Mathf.RoundToInt(s.progress * 100f) + " %";
                else if (s.phase == Phase.Ready) { right = "listo"; rightStyle = hudOk; }
                else right = PhaseText(s.phase);
                // Antes de la salida no hay posiciones: solo la lista de pilotos
                string left = (waiting || WaitingForStart ? "" : pos + ".  ") + Trim(s.name, 16);
                GUILayout.BeginHorizontal(GUILayout.Height(rowH));
                GUILayout.Label(left, style);
                GUILayout.FlexibleSpace();
                GUILayout.Label(right, rightStyle);
                GUILayout.EndHorizontal();
                pos++;
            }

            if (button)
            {
                GUILayout.Space(6f);
                if (GUILayout.Button("dar la salida ya", S.ButtonAccent, GUILayout.Height(34f))) ForceGo();
            }
            GUILayout.EndArea();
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
