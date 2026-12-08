using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Earth's city as the years have left it: under a century after 2303 the living city stands (no grass on its
    /// pavements); from a hundred years on only the ruin is left, overgrown. Checked on arrival and again whenever the
    /// Earth year changes while you are here.
    /// </summary>
    public class EarthEra : MonoBehaviour
    {
        public GameObject intact, ruined;
        public FoliageField grass;
        public float cityHalf = 310f, cityCx = 0f;
        public const float RuinAfterYears = 100f;
        int shown = -1;

        public static bool Ruined => GameState.earthYear - Story.StartYear >= RuinAfterYears;

        void Awake() { Apply(); }

        void Update() { if (Time.frameCount % 30 == 0) Apply(); }

        void Apply()
        {
            int want = Ruined ? 1 : 0;
            if (want == shown) return;
            shown = want;
            if (intact != null) intact.SetActive(want == 0);
            if (ruined != null) ruined.SetActive(want == 1);
            if (grass != null) { grass.cityCx = cityCx; grass.cityHalf = want == 0 ? cityHalf : 0f; grass.wildCityHalf = want == 1 ? cityHalf : 0f; grass.Refresh(); }
        }
    }
}
