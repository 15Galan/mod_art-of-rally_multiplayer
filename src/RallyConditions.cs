using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Condiciones del rally por etapas: un país y su lista de tramos, como el rally personalizado
    /// del juego, más la categoría, las colisiones y el nivel de daño. Cada valor admite «aleatorio»
    /// (<see cref="RaceConditions.Random"/>), igual que en la carrera rápida.
    /// </summary>
    internal sealed class RallyConditions
    {
        /// <summary>Los mismos que permite el rally personalizado del juego.</summary>
        internal const int MaxStages = 12;
        internal const int DefaultStages = 3;
        /// <summary>«normal», el del juego por defecto.</summary>
        internal const int DefaultDamage = 2;

        public int Area;
        public readonly List<RallyStage> Stages = new List<RallyStage>();
        public int CarClass;
        public bool Collisions = true;
        /// <summary>Índice en los niveles de daño del juego: 0 ninguno … 4 extremo.</summary>
        public int Damage = DefaultDamage;

        /// <summary>Con el país aleatorio, todos los tramos y sus climas también lo son.</summary>
        public bool StagesForcedRandom => Area == RaceConditions.Random;

        internal RallyConditions() => SetStageCount(DefaultStages);

        /// <summary>Añade tramos aleatorios al final o quita los últimos.</summary>
        internal void SetStageCount(int count)
        {
            count = Mathf.Clamp(count, 1, MaxStages);
            while (Stages.Count < count) Stages.Add(new RallyStage());
            if (Stages.Count > count) Stages.RemoveRange(count, Stages.Count - count);
        }
    }

    /// <summary>Un tramo del rally: tramo, sentido y meteorología, cada uno elegido o aleatorio.</summary>
    internal sealed class RallyStage
    {
        public int Scene = RaceConditions.Random;
        public RaceConditions.Direction Way = RaceConditions.Direction.Random;
        public int Weather = RaceConditions.Random;
    }
}
