namespace ArtOfRallyMultijugador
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
    }
}
