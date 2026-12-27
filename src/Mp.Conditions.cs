namespace ArtOfRallyMultiplayer
{
    /// <summary>Condiciones de la carrera: las edita el anfitrión y las ven los invitados.</summary>
    public sealed partial class Mp
    {
        /// <summary>Anfitrión: las que está eligiendo. Invitado: las últimas recibidas.</summary>
        internal RaceConditions Conditions = new RaceConditions();

        /// <summary>Se llama cuando cambian (para refrescar la pantalla).</summary>
        internal System.Action ConditionsChanged;

        /// <summary>Anfitrión: cambia las condiciones y las envía a todos.</summary>
        internal void SetConditions(RaceConditions c)
        {
            if (!IsHost || c == null) return;
            bool changed = !c.SameAs(Conditions);
            Conditions = c.Clone();
            Collisions = c.Collisions;
            if (changed) ConditionsChanged?.Invoke();
            BroadcastConditions();
        }

        void BroadcastConditions()
        {
            if (!InRoom || !IsHost) return;
            Broadcast(Packet.Build(Msg.Conditions, Conditions.Write), true);
        }

        void OnConditions(RaceConditions c)
        {
            if (c.SameAs(Conditions)) return;
            Conditions = c;
            ConditionsChanged?.Invoke();
        }

        /// <summary>Con la categoría aleatoria solo salen los grupos (2, 3, 4, B, S y A), no las de bonificación.</summary>
        const int RandomClassCount = 6;

        /// <summary>Sortea lo que sea aleatorio y construye el plan de la carrera.</summary>
        RacePlan ResolveConditions(RaceConditions c, out string problem)
        {
            problem = null;
            var areas = RaceConditions.AreasIn(CommonAreas());
            if (areas.Count == 0) { problem = "No hay ningún país que tengáis todos."; return null; }
            int area = c.Area == RaceConditions.Random ? areas[UnityEngine.Random.Range(0, areas.Count)] : c.Area;

            var scenes = RaceConditions.ScenesOf(area);
            if (scenes.Count == 0) { problem = "No hay tramos en ese país."; return null; }
            int scene = c.StageForcedRandom || c.Scene == RaceConditions.Random
                ? scenes[UnityEngine.Random.Range(0, scenes.Count)].SceneConstant : c.Scene;
            bool forward = c.Way == RaceConditions.Direction.Random ? UnityEngine.Random.value < 0.5f
                : c.Way == RaceConditions.Direction.Forward;
            var st = RaceConditions.FindStage(area, scene, forward);
            if (st == null) { problem = "No se encontró el tramo elegido."; return null; }

            var weathers = RaceConditions.WeathersOf(area);
            bool randomWeather = c.StageForcedRandom || c.Weather == RaceConditions.Random || weathers.Count == 0;
            int weather = randomWeather && weathers.Count > 0 ? (int)weathers[UnityEngine.Random.Range(0, weathers.Count)] : c.Weather;
            int carClass = c.CarClass == RaceConditions.Random ? UnityEngine.Random.Range(0, RandomClassCount) : c.CarClass;

            byte secret = 0;
            if (c.StageForcedRandom || c.Scene == RaceConditions.Random || c.Way == RaceConditions.Direction.Random) secret |= RacePlan.SecretStage;
            if (randomWeather) secret |= RacePlan.SecretWeather;
            return new RacePlan
            {
                RaceId = setupRaceId != 0 ? setupRaceId : UnityEngine.Random.Range(1, int.MaxValue),
                Area = area,
                Scene = st.SceneConstant,
                Forward = st.IsForwardStage,
                StageName = st.Name ?? "",
                Weather = weather,
                CarClass = carClass,
                Collisions = c.Collisions,
                Grid = ShuffledGrid(),
                Secret = secret,
            };
        }

        /// <summary>Anfitrión: confirma las condiciones, las sortea y pasa todos al garaje.</summary>
        internal void HostConfirmConditions()
        {
            if (!IsHost || applying) return;
            if (Members().Count < 2) { Error = "Necesitas al menos 2 pilotos en la sala."; return; }
            if (!HostSettingUp)
            {
                setupRaceId = UnityEngine.Random.Range(1, int.MaxValue);
                HostSettingUp = true;
                Broadcast(Packet.Build(Msg.Setup, w => { w.Write(setupRaceId); w.Write((byte)GameModeKind.Quick); }), true);
            }
            var p = ResolveConditions(Conditions, out string problem);
            if (p == null) { Error = problem; ShowNotice(problem, 8f); return; }
            Plan = p;
            Collisions = p.Collisions;
            LocalPhase = Phase.Garage;
            Broadcast(Packet.Build(Msg.Plan, Plan.Write), true);
            SendStateNow();
            Plugin.Log.LogInfo($"Plan drawn: area {p.Area}, stage '{p.StageName}' ({(p.Forward ? "forward" : "reverse")}), weather {p.Weather}, class {p.CarClass}, secret {p.Secret}, {p.Grid.Count} drivers.");
            ApplyPlan(p);
        }
    }
}
