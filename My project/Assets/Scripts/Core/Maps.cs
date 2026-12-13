namespace Patr.Core
{
    /// <summary>How strongly the enemy position is held.</summary>
    public enum Garrison { Light, Company, Reinforced }

    /// <summary>
    /// A map: the shape of the landscape that matters for radio links and enemy fire (the hills), and how
    /// rough the rolling ground is. The viewer builds its terrain from the same data.
    /// </summary>
    public sealed class MapPreset
    {
        public string Name, Description;
        public Hill[] Hills;
        public double Relief;       // scale of the rolling ground (1 = the default steppe)
        public int Variant;         // shifts the noise, so each map has its own ground
    }

    public static class Maps
    {
        /// <summary>The original hills. "Hill 45" hides the friendly outpost from the ground station.</summary>
        static readonly Hill Hill45 = new Hill(-250, 240, 230, 45);

        public static readonly MapPreset[] All =
        {
            new MapPreset
            {
                Name = "Rolling steppe", Relief = 1.0, Variant = 0, Hills = TerrainModel.DefaultHills,
                Description = "Gentle hills and a wooded ravine. Hill 45 hides the friendly outpost from the ground station, so supplies need a relay."
            },
            new MapPreset
            {
                Name = "Hill country", Relief = 1.5, Variant = 1,
                Description = "Many large hills. Radio links and lines of fire are broken up: relay placement matters a great deal, and low-flying drones are hard to see.",
                Hills = new[]
                {
                    Hill45, new Hill(-900, 150, 700, 110), new Hill(900, 200, 650, 95), new Hill(-1300, 900, 800, 120),
                    new Hill(1200, 1400, 900, 130), new Hill(-300, 1500, 700, 100), new Hill(450, -900, 600, 85),
                    new Hill(-1000, -700, 600, 90), new Hill(1700, -300, 700, 100), new Hill(100, -1400, 800, 110),
                    new Hill(-560, -260, 380, 60), new Hill(500, 430, 300, 50)
                }
            },
            new MapPreset
            {
                Name = "Open plain", Relief = 0.4, Variant = 2,
                Description = "Almost flat, with one low rise. Long sight lines: radio and enemy fire reach far, and nobody has cover.",
                Hills = new[] { Hill45 }
            },
        };

        public static readonly string[] GarrisonNames = { "Light", "Company", "Reinforced" };

        public static readonly string[] GarrisonDescriptions =
        {
            "2 tanks, rocket launcher, supply truck, 2 machine-gun nests, pillbox, dugouts. No radar and no AA gun: drones are rarely detected.",
            "3 tanks, rocket launcher, radar, supply truck, AA gun, 2 machine-gun nests, pillbox, 3 dugouts, supply dump.",
            "The company position plus 2 more tanks and a second AA gun: drones are detected early and shot at hard."
        };

        /// <summary>Makes a map and garrison the current ones (used by scenario generation and the viewer).</summary>
        public static void Apply(MapPreset map, Garrison garrison)
        {
            TerrainModel.Hills = map.Hills;
            TerrainModel.Relief = map.Relief;
            TerrainModel.Variant = map.Variant;
            TerrainModel.MapKey = map.Name;
            Battlefield.Garrison = garrison;
        }
    }
}
