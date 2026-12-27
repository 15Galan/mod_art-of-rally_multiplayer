using System.Collections.Generic;
using System.IO;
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

        public void Write(BinaryWriter w)
        {
            w.Write(Area); w.Write(CarClass); w.Write(Collisions); w.Write((byte)Damage);
            w.Write((byte)Stages.Count);
            foreach (var s in Stages) { w.Write(s.Scene); w.Write((byte)s.Way); w.Write(s.Weather); }
        }

        public static RallyConditions Read(BinaryReader r)
        {
            var c = new RallyConditions { Area = r.ReadInt32(), CarClass = r.ReadInt32(), Collisions = r.ReadBoolean(), Damage = r.ReadByte() };
            int n = r.ReadByte();
            if (n < 1 || n > MaxStages) throw new InvalidDataException("rally stages");
            c.Stages.Clear();
            for (int i = 0; i < n; i++)
                c.Stages.Add(new RallyStage { Scene = r.ReadInt32(), Way = (RaceConditions.Direction)r.ReadByte(), Weather = r.ReadInt32() });
            return c;
        }

        public RallyConditions Clone()
        {
            var c = new RallyConditions { Area = Area, CarClass = CarClass, Collisions = Collisions, Damage = Damage };
            c.Stages.Clear();
            foreach (var s in Stages) c.Stages.Add(new RallyStage { Scene = s.Scene, Way = s.Way, Weather = s.Weather });
            return c;
        }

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
