namespace Database.Seeder.Generation;

/// <summary>Word lists combined into model and variant names. Names repeat words on purpose so text searches match many rows.</summary>
internal static class NameLists
{
    public static readonly string[] ManufacturerSuffixes = ["Motors", "Automotive", "Motor Company", "Vehicles", "Mobility", "Autoworks"];

    public static readonly string[] AgencySuffixes = ["Auto", "Motors", "Cars", "Auto Group", "Dealership", "Auto Mall", "Car Center", "Motor Sales"];

    /// <summary>Extra car model words, mixed with Bogus's vehicle model names.</summary>
    public static readonly string[] CarModels =
    [
        "Aurora", "Vista", "Horizon", "Summit", "Meridian", "Solstice", "Zephyr", "Atlas", "Nova", "Orbit", "Pulse", "Strada",
        "Terra", "Vento", "Breeze", "Cascade", "Canyon", "Coast", "Harbor", "Ridge", "Falcon", "Hawk", "Lynx", "Puma", "Comet",
        "Quasar", "Nimbus", "Monarch", "Regent", "Envoy", "Voyager", "Pioneer", "Scout", "Trek", "Venture", "Element", "Spark",
        "Ion", "Echo", "Prism", "Crest", "Apex", "Vertex", "Vector", "Axis", "Alto", "Cielo", "Kappa", "Sigma", "Zenith", "Avalon"
    ];

    public static readonly string[] CarModelSuffixes =
        ["Cross", "Plus", "Sport", "GT", "Touring", "Hybrid", "EV", "Max", "Pro", "Coupe", "Wagon", "Hatchback", "Sedan", "Van", "X", "Active"];

    public static readonly string[] MotorcycleModels =
    [
        "Scrambler", "Street", "Trail", "Cruiser", "Adventure", "Roadster", "Classic", "Bobber", "Cafe Racer", "Tourer",
        "Enduro", "Supermoto", "Naked", "Sport", "Chopper", "Commuter", "Rider", "Bolt", "Fury", "Dash"
    ];

    public static readonly string[] MotorcycleModelSuffixes = ["R", "S", "RS", "GT", "X", "Pro", "Classic", "Adventure"];

    public static readonly string[] CarTrims =
    [
        "Base", "S", "SE", "SEL", "LX", "EX", "EX-L", "Sport", "Touring", "Limited", "Premium", "Platinum", "Titanium", "GT",
        "R-Line", "Signature", "Luxury", "Elite", "Active", "Comfort"
    ];

    public static readonly string[] CarPowertrains =
    [
        "1.0 Turbo", "1.5", "1.5 Turbo", "1.6", "2.0", "2.0 Turbo", "2.5", "2.0 Diesel", "3.0 V6", "3.5 V6", "4.0 V8", "Hybrid",
        "Plug-in Hybrid", "Electric", "Long Range Electric"
    ];

    public static readonly string[] CarDrivetrains = ["", "", "", " AWD", " FWD", " 4x4"];

    public static readonly string[] MotorcycleTrims = ["Standard", "ABS", "Pro", "Rally", "Touring", "SE", "Limited", "Cafe", "Street", "Sport"];

    public static readonly string[] MotorcycleEngines = ["125cc", "250cc", "300cc", "400cc", "650cc", "750cc", "900cc", "1000cc", "1200cc", "Electric"];

    /// <summary>Colors and how common each one is (white, black, grey and silver dominate, like real sales).</summary>
    public static readonly (string Name, double Weight)[] Colors =
    [
        ("White", 25), ("Black", 20), ("Grey", 15), ("Silver", 12), ("Blue", 9), ("Red", 8), ("Brown", 3), ("Green", 2),
        ("Beige", 2), ("Orange", 1), ("Yellow", 1), ("Gold", 1), ("Pearl White", 0.5), ("Midnight Blue", 0.5), ("Purple", 0.3)
    ];

    /// <summary>Bogus locales for customer names, emails and phone numbers, with how common each one is.</summary>
    public static readonly (string Locale, double Weight)[] CustomerLocales =
    [
        ("en", 40), ("en_GB", 10), ("de", 8), ("fr", 8), ("es", 8), ("vi", 8), ("it", 6), ("pt_BR", 6), ("ja", 6)
    ];
}
