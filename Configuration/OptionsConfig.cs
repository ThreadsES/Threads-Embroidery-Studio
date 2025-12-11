namespace ThreadsES.Configuration;

public static class OptionsConfig
{
    // Ruler appearance options
    public static bool UseRealisticWoodRuler { get; set; } = false;
    public static bool UseBevelEdges { get; set; } = true;
    public static bool UseBurnedTickMarks { get; set; } = false;
    public static bool UseRotatedVerticalText { get; set; } = true;

    // Orbit settings
    public static double OrbitalSpacing { get; set; } = 24; // distance added to radius
}
