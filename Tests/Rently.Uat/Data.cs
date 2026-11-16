namespace Uat;

public sealed record Person(string Key, string Name, string Email, string Mobile, string Emirate, string Area);
public sealed record Item(string Key, string Owner, int CategoryId, string Name, string Brand, string Model, string Condition, decimal Daily, decimal? Weekly, decimal? Monthly,
    decimal Deposit, decimal Replacement, bool Instant, string Policy, string Description, string[] Specs, (string Name, decimal Amount, string Basis)[] Charges);

/// <summary>The demo world: people, members' shops and items. Every account uses the password <see cref="Password"/> at the end of the run.</summary>
public static class Data
{
    public const string Password = "Demo@2026";
    public const string StrongPassword = "Uat-Strong-Pass-2026!"; // used while registering (app policy blocks Demo@2026); reset to Password at the end
    /// <summary>The project folder (Tests/Rently.Uat) — photos are generated into its img/ folder by make-images.ps1.</summary>
    public static readonly string ProjectDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
    public static string Img(string name) => Path.Combine(ProjectDir, "img", name);

    /// <summary>Real (public-domain / CC0) photos for an item, in display order: photos/&lt;key&gt;/1.jpg, 2.jpg, ...
    /// Sources are listed in photos/manifest-*.csv. Empty when the photos haven't been downloaded.</summary>
    public static string[] Photos(string key)
    {
        var dir = Path.Combine(ProjectDir, "photos", key);
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.jpg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
    }
    public static string PhotoFile(string folder, string name) => Path.Combine(ProjectDir, "photos", folder, name);

    public static readonly Person[] Customers =
    {
        new("sara", "Sara Al Mansoori", "sara@rently.test", "+971501110001", "Dubai", "Jumeirah"),
        new("omar", "Omar Haddad", "omar@rently.test", "+971501110002", "Abu Dhabi", "Al Reem Island"),
        new("priya", "Priya Nair", "priya@rently.test", "+971501110003", "Dubai", "Dubai Marina"),
        new("james", "James Carter", "james@rently.test", "+971501110004", "Sharjah", "Al Majaz"),
        new("aisha", "Aisha Rahman", "aisha@rently.test", "+971501110005", "Dubai", "Al Barsha"),
    };

    /// <summary>Members join through the real flow: register, verify ID, apply, get approved by Rently.</summary>
    public static readonly (Person P, string Shop, string Bio, string Address, string Bank, string Iban)[] Members =
    {
        (new("khalid", "Khalid Al Suwaidi", "khalid@rently.test", "+971502220001", "Dubai", "JLT"), "Khalid's Camera Kit",
            "Professional photographer renting out well-kept camera bodies, lenses, drones and lighting. Everything is cleaned and tested before each rental.",
            "Cluster D, Lake Point Tower, Apartment 1204, JLT", "Emirates NBD", "AE070331234567890123456"),
        (new("fatima", "Fatima Al Hashimi", "fatima@rently.test", "+971502220002", "Dubai", "Al Quoz"), "Fatima Events & Party",
            "Event planner with a warehouse of sound, lighting, dance floors and party gear for weddings, birthdays and corporate events in Dubai.",
            "Warehouse 14, Street 8, Al Quoz Industrial Area 3", "ADCB", "AE030030000012345678901"),
        (new("rahul", "Rahul Menon", "rahul@rently.test", "+971502220003", "Sharjah", "Al Nahda"), "Rahul Tools & DIY",
            "Contractor with professional power tools, ladders and cleaning machines. Borrow pro-grade tools for your weekend project instead of buying.",
            "Villa 22, Street 5, Al Nahda 1, Sharjah", "Mashreq", "AE970260001015555555501"),
        (new("noura", "Noura Al Ketbi", "noura@rently.test", "+971502220004", "Abu Dhabi", "Khalifa City"), "Desert Camping Co.",
            "Weekend camper sharing complete desert camping setups, coolers, paddle boards and 4x4 recovery gear. Kits are packed and checked before every trip.",
            "Villa 9, Street 21, Khalifa City A, Abu Dhabi", "First Abu Dhabi Bank", "AE750350000000123456789"),
    };

    static (string, decimal, string)[] NoCharges => Array.Empty<(string, decimal, string)>();
    public static readonly Item[] Items =
    {
        // Demo Member (existing account member@rently.test)
        new("ps5", "member", 1, "PlayStation 5 with 2 Controllers", "Sony", "PS5 Disc Edition", "Excellent", 75, 420, 1300, 500, 2200, true, "Moderate",
            "PlayStation 5 disc edition with two DualSense controllers, charging dock and five popular games. Perfect for a gaming weekend or a party.", new[] { "Storage|825 GB", "Controllers|2 DualSense", "Games|5 included" }, NoCharges),
        new("macbook", "member", 12, "MacBook Pro 14-inch M3", "Apple", "MacBook Pro 14 M3", "Like new", 140, 800, 2600, 2000, 7500, false, "Strict",
            "Apple MacBook Pro 14-inch with M3 chip, 16 GB RAM and 512 GB SSD. Ideal for events, presentations and short projects. Wiped and reset after every rental.", new[] { "Chip|Apple M3", "Memory|16 GB", "Storage|512 GB SSD" }, NoCharges),
        new("keyboard", "member", 11, "Yamaha Digital Piano 88 Keys", "Yamaha", "P-145", "Very good", 60, 350, 1100, 400, 2400, true, "Flexible",
            "Yamaha P-145 digital piano with 88 weighted keys, stand, sustain pedal and headphones. Great for practice, recitals and home events.", new[] { "Keys|88 weighted", "Includes|Stand, pedal, headphones" }, NoCharges),

        new("sony-a7iv", "khalid", 2, "Sony A7 IV Mirrorless Kit", "Sony", "ILCE-7M4", "Excellent", 180, 1050, 3600, 1500, 11000, true, "Moderate",
            "Sony A7 IV full-frame mirrorless camera with the FE 28-70mm lens, two batteries, charger and a 128 GB card. Sensor cleaned before every rental.",
            new[] { "Sensor|33 MP full-frame", "Lens|FE 28-70mm f/3.5-5.6", "Video|4K 60p", "Batteries|2" }, new[] { ("Extra 128GB card", 20m, "Per booking") }),
        new("canon-r6", "khalid", 2, "Canon EOS R6 with RF 24-105mm", "Canon", "EOS R6", "Very good", 170, 990, 3400, 1500, 10000, false, "Moderate",
            "Canon EOS R6 full-frame body with the RF 24-105mm f/4L lens. Excellent autofocus for weddings and events. Includes two batteries and a padded bag.",
            new[] { "Sensor|20 MP full-frame", "Lens|RF 24-105mm f/4L", "Stabilisation|In-body" }, NoCharges),
        new("dji-mini4", "khalid", 1, "DJI Mini 4 Pro Drone Fly More", "DJI", "Mini 4 Pro", "Like new", 120, 700, 2300, 1000, 4500, true, "Strict",
            "DJI Mini 4 Pro Fly More combo with three batteries, ND filters and the RC 2 controller. Under 249 g. Renter must follow GCAA drone rules in the UAE.",
            new[] { "Weight|249 g", "Batteries|3", "Video|4K 100fps" }, new[] { ("ND filter set", 15m, "Per booking") }),
        new("gopro-12", "khalid", 2, "GoPro HERO12 Adventure Bundle", "GoPro", "HERO12 Black", "Excellent", 55, 320, 1000, 400, 1800, true, "Flexible",
            "GoPro HERO12 Black with chest mount, floaty handle and two batteries. Waterproof to 10 m, ideal for diving, karting and desert trips.",
            new[] { "Video|5.3K", "Waterproof|10 m", "Mounts|Chest, floaty, helmet" }, NoCharges),

        new("pa-system", "fatima", 6, "JBL PA Sound System 2kW", "JBL", "EON715 pair", "Very good", 350, 2000, 6500, 1500, 9000, false, "Moderate",
            "Two JBL EON715 powered speakers with stands, an 8-channel mixer and two wireless microphones. Enough for weddings and corporate events up to 200 guests.",
            new[] { "Power|2 x 1300 W", "Mics|2 wireless", "Mixer|8 channel" }, new[] { ("Delivery and setup in Dubai", 250m, "Per booking"), ("Sound technician", 400m, "Per day") }),
        new("led-dance-floor", "fatima", 6, "LED Dance Floor 4x4m", "Generic", "Pixel LED 16sqm", "Good", 900, 5000, null, 3000, 25000, false, "Strict",
            "4 x 4 metre wireless LED dance floor with DMX control and preset patterns. Delivery, installation and dismantling by our crew are included in the price.",
            new[] { "Size|4 x 4 m", "Control|Wireless DMX" }, NoCharges),
        new("projector", "fatima", 6, "Epson Full HD Projector + Screen", "Epson", "EB-FH52", "Excellent", 140, 800, 2500, 800, 4000, true, "Moderate",
            "Epson Full HD 3500-lumen projector with a 120-inch tripod screen, HDMI cables and a clicker. Great for outdoor movie nights and conferences.",
            new[] { "Brightness|3500 lumens", "Screen|120 inch tripod" }, NoCharges),
        new("bouncy-castle", "fatima", 7, "Kids Bouncy Castle 4x4m", "Happy Hop", "Castle 9017", "Good", 300, null, null, 500, 3000, true, "Flexible",
            "Colourful 4 x 4 metre bouncy castle with blower and stakes, suitable for children aged 3 to 12. Cleaned and sanitised after every party.",
            new[] { "Size|4 x 4 m", "Ages|3 to 12" }, new[] { ("Delivery in Dubai", 150m, "Per booking") }),
        new("popcorn", "fatima", 7, "Popcorn Machine with Cart", "Great Northern", "Vintage cart", "Very good", 120, 650, null, 300, 1500, true, "Flexible",
            "Vintage-style popcorn machine on a wheeled cart, makes 100 servings per hour. Includes starter kit for 50 servings and paper bags.",
            new[] { "Output|100 servings/hour", "Includes|Starter kit 50 servings" }, NoCharges),

        new("bosch-drill", "rahul", 3, "Bosch Professional Hammer Drill", "Bosch", "GSB 18V-55", "Excellent", 40, 220, 700, 200, 900, true, "Flexible",
            "Bosch Professional 18V cordless hammer drill with two 4 Ah batteries, fast charger and a 35-piece drill and bit set in an L-Boxx case.",
            new[] { "Voltage|18 V", "Batteries|2 x 4 Ah", "Bits|35 piece set" }, NoCharges),
        new("pressure-washer", "rahul", 3, "Karcher K5 Pressure Washer", "Karcher", "K5 Power Control", "Very good", 65, 360, 1100, 300, 1600, true, "Flexible",
            "Karcher K5 pressure washer with patio cleaner, car brush and 8 m hose. Great for villas, terraces and cars. Water hose connection required.",
            new[] { "Pressure|145 bar", "Hose|8 m" }, NoCharges),
        new("ladder", "rahul", 3, "Telescopic Aluminium Ladder 5m", "Werner", "Telescopic 5m", "Good", 30, 160, 500, 150, 700, true, "Flexible",
            "EN131 certified telescopic aluminium ladder that extends to 5 metres and folds to under 1 metre for transport in a car boot.",
            new[] { "Height|5 m", "Standard|EN131" }, NoCharges),
        new("tile-cutter", "rahul", 3, "Electric Tile Cutter 800mm", "Rubi", "DC-250 800", "Good", 90, 500, null, 500, 3500, false, "Moderate",
            "Rubi electric wet tile cutter for tiles up to 800 mm with folding stand and water tray. Blade checked and replaced when worn.",
            new[] { "Cut length|800 mm", "Blade|250 mm diamond" }, NoCharges),

        new("tent-6p", "noura", 8, "Coleman 6-Person Family Tent", "Coleman", "Skydome 6", "Very good", 70, 380, 1200, 300, 1300, true, "Moderate",
            "Coleman Skydome six-person tent with porch, pegs and footprint. Sets up in about 15 minutes. Cleaned and dried after every trip.",
            new[] { "Sleeps|6", "Setup|15 minutes" }, NoCharges),
        new("camping-kit", "noura", 8, "Desert Camping Kit for 4", "Mixed", "Desert Kit 4", "Good", 220, 1250, null, 800, 4500, true, "Moderate",
            "Complete desert camping kit for four: tent, four chairs, folding table, gas stove, lantern, cooler and rug. Just add food and firewood.",
            new[] { "People|4", "Includes|Tent, chairs, table, stove, lantern, cooler, rug" }, new[] { ("Firewood bundle", 35m, "Per booking") }),
        new("cooler", "noura", 8, "Yeti Tundra 65 Cooler", "Yeti", "Tundra 65", "Excellent", 45, 250, 800, 300, 1600, true, "Flexible",
            "Yeti Tundra 65 hard cooler that keeps ice for up to five days. Bear-proof and perfect for desert camping and beach days.",
            new[] { "Capacity|57 L", "Ice retention|Up to 5 days" }, NoCharges),
        new("recovery-kit", "noura", 9, "4x4 Sand Recovery Kit", "Maxtrax", "MKII kit", "Very good", 80, 450, null, 400, 2200, true, "Moderate",
            "Desert recovery kit: two Maxtrax boards, portable compressor, tyre gauge, soft shackles and a 9 m kinetic strap. Essential for dune bashing.",
            new[] { "Boards|2 Maxtrax MKII", "Compressor|12 V portable" }, NoCharges),

        // Showcase additions (photos phase): fill every category so the catalogue looks like a live marketplace.
        new("nintendo-switch", "member", 1, "Nintendo Switch OLED with 4 Games", "Nintendo", "Switch OLED", "Excellent", 45, 260, 850, 400, 1600, true, "Flexible",
            "Nintendo Switch OLED with dock, two Joy-Con pairs and four family games including Mario Kart 8. Great for staycations, parties and long weekends.",
            new[] { "Screen|7-inch OLED", "Controllers|2 Joy-Con pairs", "Games|4 included" }, NoCharges),
        new("vr-headset", "member", 1, "Meta Quest 3 VR Headset 512GB", "Meta", "Quest 3", "Like new", 70, 400, 1300, 600, 2300, true, "Moderate",
            "Meta Quest 3 mixed-reality headset with 512 GB, both controllers, a comfort strap and a charging dock. Lenses cleaned and face pad replaced after every rental.",
            new[] { "Storage|512 GB", "Includes|2 controllers, elite strap, dock" }, NoCharges),
        new("guitar", "member", 11, "Yamaha FG800 Acoustic Guitar", "Yamaha", "FG800", "Very good", 35, 190, 600, 200, 900, true, "Flexible",
            "Yamaha FG800 solid-top acoustic guitar with padded gig bag, strap, tuner and spare strings. Freshly set up and restrung before each rental.",
            new[] { "Top|Solid spruce", "Includes|Gig bag, tuner, strap, capo" }, NoCharges),
        new("dj-controller", "fatima", 11, "Pioneer DJ DDJ-FLX6 Controller", "Pioneer DJ", "DDJ-FLX6", "Very good", 110, 620, null, 600, 3000, false, "Moderate",
            "Four-channel Pioneer DJ controller that works with rekordbox and Serato, with headphones and all cables. Pair it with our PA system for a full party set-up.",
            new[] { "Channels|4", "Software|rekordbox, Serato DJ", "Includes|Headphones, USB and RCA cables" }, new[] { ("DJ for 4 hours", 900m, "Per booking") }),
        new("telephoto-lens", "khalid", 2, "Canon RF 70-200mm f/2.8 Lens", "Canon", "RF 70-200mm f/2.8L IS USM", "Excellent", 120, 700, 2300, 1200, 9500, true, "Moderate",
            "Canon RF 70-200mm f/2.8L telephoto zoom with hood, both caps and a padded case. The go-to lens for weddings, sport and wildlife.",
            new[] { "Mount|Canon RF", "Aperture|f/2.8 constant", "Stabilisation|5 stops" }, NoCharges),
        new("gimbal", "khalid", 2, "DJI RS 3 Camera Gimbal", "DJI", "RS 3", "Like new", 60, 340, 1100, 500, 2000, true, "Flexible",
            "DJI RS 3 three-axis gimbal for mirrorless cameras up to 3 kg, with quick-release plates, tripod grip and a spare battery grip.",
            new[] { "Payload|3 kg", "Battery|12 hours" }, NoCharges),
        new("majlis-set", "fatima", 4, "Outdoor Majlis Seating Set", "Fatima Events", "Majlis 12-seat", "Very good", 450, 2500, null, 1000, 8000, false, "Moderate",
            "Traditional floor majlis for 12 guests: cushions, back rests, rugs and two low tables. Ideal for Ramadan gatherings, weddings and garden parties.",
            new[] { "Seats|12 guests", "Includes|Cushions, back rests, rugs, 2 tables" }, new[] { ("Delivery and setup in Dubai", 200m, "Per booking") }),
        new("chocolate-fountain", "fatima", 7, "Chocolate Fountain 5-Tier", "Sephra", "Select 5-tier", "Very good", 150, 800, null, 300, 2500, true, "Flexible",
            "Commercial five-tier chocolate fountain that serves up to 150 guests, with skewers and serving bowls. Cleaned and food-safe certified.",
            new[] { "Tiers|5", "Guests|Up to 150" }, new[] { ("Belgian chocolate 4 kg", 180m, "Per booking") }),
        new("generator", "rahul", 3, "Honda 3kW Portable Generator", "Honda", "EU30i", "Very good", 120, 650, 2000, 800, 9000, false, "Moderate",
            "Quiet Honda inverter generator for outdoor events, camps and site work. Runs up to 7 hours on a tank. Delivered fuelled and tested.",
            new[] { "Output|3 kW", "Runtime|Up to 7 hours", "Noise|52 dB" }, NoCharges),
        new("lawn-mower", "rahul", 3, "Cordless Lawn Mower 40V", "Makita", "DLM432", "Good", 55, 300, 950, 300, 1800, true, "Flexible",
            "Makita 40V cordless lawn mower with grass box and two batteries. Light, quiet and perfect for villa gardens.",
            new[] { "Cut width|43 cm", "Batteries|2 x 18 V" }, NoCharges),
        new("kayak", "noura", 5, "Two-Person Sit-on-Top Kayak", "Pelican", "Tandem 12", "Good", 110, 600, null, 500, 3000, true, "Moderate",
            "Stable two-person sit-on-top kayak with two paddles, life jackets and roof-rack straps. Perfect for Khor Kalba mangroves and Al Mamzar beach.",
            new[] { "Length|3.7 m", "Includes|2 paddles, 2 life jackets, straps" }, NoCharges),
        new("telescope", "noura", 8, "Celestron 8-inch Telescope", "Celestron", "NexStar 8SE", "Excellent", 95, 520, null, 800, 6000, false, "Strict",
            "Celestron NexStar 8SE computerised telescope with tripod and two eyepieces. Made for desert stargazing nights away from the city lights.",
            new[] { "Aperture|203 mm", "Mount|Computerised GoTo" }, NoCharges),
        new("mountain-bike", "noura", 5, "Trek Marlin 7 Mountain Bike", "Trek", "Marlin 7", "Very good", 85, 480, 1500, 600, 4000, true, "Moderate",
            "Trek Marlin 7 hardtail mountain bike with hydraulic disc brakes and a helmet. Ready for Hatta and Mushrif Park trails.",
            new[] { "Frame|M / L available", "Gears|1 x 10", "Includes|Helmet, lock" }, NoCharges),
    };

    /// <summary>Rently-owned inventory created by staff in the admin portal.</summary>
    public static readonly (string Key, int Cat, string Name, string Desc, decimal Daily, decimal Deposit, string Loc, string Tag)[] RentlyInventory =
    {
        ("ebike", 9, "Electric City Bike", "Lightweight electric city bike with 50 km range, helmet and lock. Charged and safety-checked at our hub before every rental.", 85, 600, "DXB-MAR", "RN-EB-001"),
        ("suit", 10, "Designer Tuxedo Set", "Black slim-fit tuxedo with shirt, bow tie and cufflinks, sizes 48 to 54. Dry-cleaned after every rental by our partner laundry.", 180, 500, "DXB-MAR", "RN-TX-004"),
        ("chairs-tables", 4, "Folding Tables and Chairs Set", "Set of four folding banquet tables and 24 padded chairs for parties and majlis gatherings. Delivery available from our hub.", 150, 400, "DXB-MAR", "RN-FT-010"),
        ("paddleboard", 5, "Inflatable Paddle Board", "Stable 10'6\" inflatable paddle board with paddle, pump, leash and dry bag. Great for Kite Beach and Al Mamzar.", 90, 500, "AUH-REEM", "RN-SUP-002"),
        ("treadmill", 5, "Foldable Treadmill", "Foldable home treadmill up to 12 km/h for users up to 120 kg. Delivery and pickup from the Abu Dhabi hub.", 70, 800, "AUH-REEM", "RN-TM-003"),
        ("godox-lights", 2, "Godox Studio Lighting Kit", "Two Godox SL60W LED lights with softboxes, stands and carry bag. Ideal for product shoots and interviews.", 110, 700, "DXB-MAR", "RN-LT-006"),
        ("standing-desk", 12, "Home Office Desk and Chair Set", "Home office set: a 140 x 70 cm desk with cable tray and a fully adjustable ergonomic mesh chair. Delivered and assembled by our team.", 45, 400, "AUH-REEM", "RN-SD-012"),
        ("stroller", 13, "Baby Travel Stroller", "Compact travel stroller that folds with one hand and fits in overhead lockers. Rain cover and cup holder included. Sanitised after every rental.", 35, 300, "DXB-MAR", "RN-BS-013"),
        ("e-scooter", 9, "Electric Scooter", "Foldable electric scooter with 30 km range and 25 km/h top speed, helmet included. Ride only where scooters are allowed.", 60, 500, "AUH-REEM", "RN-ES-014"),
    };}
