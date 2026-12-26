namespace SignalGen;

/// <summary>
/// The test library. Numbers are part of the measurement strip that goes out with the picture, so the far end knows which
/// test it is looking at: add new tests at the end of a category, never renumber.
/// </summary>
public static class Catalog
{
    public static readonly (string id, string name, int first, string blurb)[] Cats =
    {
        ("video", "Video", 1, "Charts for level, colour, resolution and geometry"),
        ("motion", "Motion", 110, "Movement, cuts, fades and cadence"),
        ("graphics", "Graphics", 150, "Titles, tickers, logos and fine text"),
        ("audio", "Audio", 200, "Level, channels, loudness, distortion and dropouts"),
        ("sync", "Sync", 300, "Lip sync, deliberate offsets, clock drift and countdowns"),
        ("stream", "Stream", 350, "Codecs, frame rates, captions, cues and transport stream faults"),
        ("load", "Load", 480, "Hard-to-encode pictures, bitrate steps, many streams, long runs"),
        ("network", "Network", 560, "Loss, jitter, delay, outages and limits on the SRT link"),
    };

    static readonly List<TestDef> _all = Make();
    public static IReadOnlyList<TestDef> All => _all;
    public static TestDef? Get(int num) => _all.FirstOrDefault(t => t.Num == num);
    public static TestDef? Get(string idOrNum) => int.TryParse(idOrNum, out var n) ? Get(n) : _all.FirstOrDefault(t => t.Id == idOrNum);

    static string N(double v) => Tones.N(v);

    static List<TestDef> Make()
    {
        var L = new List<TestDef>(); string cat = "", group = ""; int num = 0;
        void Cat(string id) { cat = id; num = Cats.First(c => c.id == id).first; }
        TestDef Add(string id, string name, string what, string look)
        {
            var t = new TestDef { Num = num++, Id = id, Cat = cat, Group = group, Name = name, What = what, Look = look };
            if (L.Any(x => x.Num == t.Num || x.Id == id)) throw new InvalidOperationException("duplicate test " + id);
            L.Add(t); return t;
        }
        void Still(string id, string pat, string name, string what, string look, Override? ov = null, Func<Graph, string>? extra = null)
        { var t = Add(id, name, what, look); t.Still = pat; t.Over = ov; t.Video = extra; t.Channels = Tones.Stereo(1000); }
        void Vid(string id, string name, Func<Graph, string> v, string what, string look, Override? ov = null, string? warn = null, bool beep = false)
        { var t = Add(id, name, what, look); t.Video = v; t.Over = ov; t.Warn = warn; if (beep) { t.Audio = Tones.Beep; t.SyncMs = 0; } else t.Channels = Tones.Stereo(1000); }

        // =============================================================== VIDEO
        Cat("video"); group = "Colour bars";
        Still("bars-rp219", "rp219", "SMPTE HD bars (RP 219)", "The whole colour path: 75 % bars, 100 % patches, a ramp and PLUGE in one picture.", "Vectorscope dots sit in their boxes. The +2 % PLUGE strip is just visible, the -2 % strip is not.");
        Still("bars-smpte-sd", "smpte-sd", "SMPTE SD bars (EG 1)", "The classic SD bars with -I, +Q and PLUGE, for older monitors and SD paths.", "With blue-only on, the bars and the strip below them match in brightness.");
        Still("bars-ebu75", "bars75", "EBU bars 100/0/75/0", "Colour levels and saturation, European layout with 100 % white.", "White reads 100 % on the waveform and the colours read 75 %.");
        Still("bars-75", "bars75w75", "75 % bars, full height", "Colour levels with nothing else in the picture. Easiest for a waveform monitor.", "Every bar is flat from top to bottom and the steps go down evenly.");
        Still("bars-100", "bars100", "100 % bars, full height", "Full saturation. Shows clipping or a legaliser in the path.", "Yellow and cyan keep their full height. A flattened top means something is limiting colour.");
        Still("bars-red", "bars-red", "75 % bars over red", "Red carries the most colour noise and shows quantising first.", "The red half is smooth, with no blocks or crawling.");
        Still("bars-reverse", "bars-rev", "Bars over reversed bars", "Left/right flips and line-up of a split path.", "White is top left. If it is top right, something mirrored the picture.");
        Still("matrix", "matrix", "BT.601 / BT.709 matrix check", "Finds a wrong colour matrix, the usual reason greens and reds shift in a conversion.", "Run the far-end check: it names the wrong matrix. By eye, green turns yellowish and red turns orange.");
        Still("colorchecker", "colorchecker", "24-patch colour chart", "Natural colours: skin, sky, foliage and a six-step grey scale.", "The grey row is neutral, with no tint in any step.");
        Still("skin", "skin", "Skin tones, 8 shades × 4 levels", "Skin reproduction from light to dark, the first thing viewers notice.", "All 32 patches are distinct, and none turns green or magenta.");
        group = "HDR and wide colour";
        Still("hlg-bars", "hlg-bars", "HLG colour bars (BT.2111 layout)", "An HDR path set to HLG, with BT.709 colours at bottom left for reference.", "The receiver reports BT.2020 / HLG and the 109 % step is brighter than the 100 % step.", new() { Color = "hlg", Codec = "hevc", Depth = 10, Profile = "main10" });
        Still("pq-bars", "pq-bars", "PQ colour bars (BT.2111 layout)", "An HDR path set to PQ (HDR10 without mastering data).", "The receiver reports BT.2020 / PQ. A washed-out picture means the PQ flag was lost.", new() { Color = "pq", Codec = "hevc", Depth = 10, Profile = "main10" });
        Still("pq-nits", "pq-steps", "PQ steps, 0 to 4000 nits", "Where the display or the tone mapper stops getting brighter. The steps are 0, 1, 5, 10, 50, 100, 203, 400, 600, 1000, 2000 and 4000 nits.", "Count the steps you can tell apart from the left.", new() { Color = "pq", Codec = "hevc", Depth = 10, Profile = "main10" });
        Still("hlg-steps", "hlg-steps", "HLG steps, 0 to 109 %", "Tone scale of an HLG path. 75 % is reference white.", "The steps above 75 % are still separate. If they merge, the path is treating HLG as SDR.", new() { Color = "hlg", Codec = "hevc", Depth = 10, Profile = "main10" });
        Still("gamut-2020", "gamut2020", "BT.709 inside BT.2020 colours", "Wide colour. In each pair the left half is the BT.709 colour and the right half the full BT.2020 colour.", "The two halves differ. If they look the same, the colour was squeezed to BT.709.", new() { Color = "hlg", Codec = "hevc", Depth = 10, Profile = "main10" });
        group = "Levels";
        Still("pluge", "pluge", "PLUGE and white steps", "Black level and contrast on the monitor at the far end.", "Adjust brightness until the left strip disappears and the middle one is just visible.");
        Still("near-black", "near-black", "Near-black steps", "Shadow detail: strips from -4 % to 8 %.", "The strips from +1 % up can be told apart. If they can't, blacks are crushed.");
        Still("near-white", "near-white", "Near-white steps", "Highlight detail: strips from 92 % to 108 %.", "Strips are visible on both sides of 100 %. If the right ones vanish, whites are clipped.");
        Still("excursion", "excursion", "Sub-black and super-white", "Code values 4 to 1019, outside the normal 64 to 940. Shows whether the path clips them.", "The far left is below black and the far right is above white on a waveform.");
        Still("ramp-h", "ramp-h", "Grey ramp, left to right", "Linearity and banding from black to white.", "A straight diagonal line on the waveform, with no steps or kinks.");
        Still("ramp-v", "ramp-v", "Grey ramp, top to bottom", "Vertical shading and banding.", "Smooth from top to bottom.");
        Still("ramp-full", "ramp-code", "Full code-range ramp", "Every code value from 4 to 1019. Shows exactly where the path clips.", "Flat ends on the waveform mark the clip points.");
        Still("ramp-shallow", "ramp-shallow", "Shallow ramp (banding)", "A ramp only 7 % tall, spread over the full width. The hardest case for 8-bit paths.", "8-bit shows about 15 wide bands, and a true 10-bit path about 60 faint ones.");
        Still("ramp-shallow-10", "ramp-shallow", "Shallow ramp, 10-bit", "The same ramp sent as 10-bit HEVC, to prove the path keeps 10 bits.", "Much smoother than the 8-bit version. If the two look the same, something is cutting to 8 bits.", new() { Codec = "hevc", Depth = 10, Profile = "main10" });
        Still("ramp-dark", "ramp-dark", "Dark glow (spotlight fade)", "Banding in dark gradients, like a stage spotlight or a night sky.", "The glow fades without rings or blocks.");
        Still("ramp-rgb", "ramp-rgb", "Colour ramps", "Linearity of each colour from black to full.", "No ramp changes hue on the way.");
        Still("ramp-chroma", "ramp-chroma", "Cb and Cr ramps", "The two colour-difference channels at constant brightness.", "Smooth colour change on both halves, neutral in the middle.");
        Still("steps-5", "steps-5", "5-step staircase", "Quick level check: 0, 25, 50, 75 and 100 %.", "Five flat steps at the right heights.");
        Still("steps-11", "steps-11", "11-step staircase", "Gamma and linearity in 10 % steps.", "Eleven even steps.");
        Still("steps-21", "steps-21", "21-step staircase", "Fine gamma check in 5 % steps.", "Every step is separate, including the two darkest and the two brightest.");
        Still("steps-cross", "steps-cross", "Crossed staircases", "A rising and a falling staircase together, which shows tilt and black/white imbalance.", "The two staircases cross exactly at centre.");
        group = "Resolution";
        Still("multiburst", "multiburst", "Multiburst", "Horizontal detail in seven bursts from 0.02 to 0.5 cycles per pixel. 0.5 is one pixel on, one off.", "All bursts keep the same height on the waveform. A shrinking right end means softening or scaling.");
        Still("multiburst-c", "multiburst-c", "Colour multiburst", "Colour detail. 4:2:0 and 4:2:2 can only carry the first four bursts.", "Bursts up to 0.2 are clear and the last two go grey.");
        Still("sweep-h", "sweep-h", "Horizontal frequency sweep", "Continuous sweep to the finest detail. Finds notches and filters.", "The pattern keeps its contrast to the right edge.");
        Still("sweep-v", "sweep-v", "Vertical frequency sweep", "The same from top to bottom. Shows bad deinterlacing or vertical scaling.", "Contrast is kept to the bottom edge with no flicker.");
        Still("zone", "zone", "Zone plate", "All frequencies in all directions. Any scaler in the path shows up as extra circles.", "One set of circles, centred. Extra ghost circles mean scaling or aliasing.");
        Still("zone-c", "zone-c", "Colour zone plate", "Colour sampling and chroma filtering.", "Clean colour circles near the centre, fading outwards.");
        Still("siemens", "siemens", "Siemens star", "Focus and resolution, and how evenly each direction is treated.", "The grey blur in the middle is small and round.");
        Still("wedges", "wedges", "Resolution wedges", "Detail that gets steadily finer, lines on top and columns below.", "Note where the lines turn to grey: that is the real resolution.");
        Still("checker-1", "checker-1", "1-pixel checkerboard", "Proves the picture is pixel-for-pixel. It is also very heavy for an encoder.", "Even grey, with no moiré. Any pattern means the picture was scaled.");
        Still("checker-2", "checker-2", "2-pixel checkerboard", "Pixel-exact check that survives 4:2:0.", "A fine, even grid.");
        Still("lines-h1", "hlines-1", "1-pixel lines", "Single-line detail. On an interlaced path it turns into flicker.", "Steady fine lines. Flicker means interlacing somewhere.");
        Still("lines-h2", "hlines-2", "2-pixel lines", "Line pairs, for testing deinterlacers.", "Steady lines.");
        Still("lines-v1", "vlines-1", "1-pixel columns", "Finest horizontal detail over the full picture.", "Even columns with no wide beat pattern.");
        Still("lines-v2", "vlines-2", "2-pixel columns", "Half the finest detail. Every HD path should pass it.", "Crisp columns.");
        Still("pulse-bar", "pulse-bar", "Pulse and bar", "Edge response: narrow pulses beside a full white bar.", "The pulses are symmetrical. A ghost to the right means ringing or sharpening.");
        Still("chroma-420", "chroma-420", "Chroma subsampling detector", "Red/blue columns, then lines, then wide columns. It tells 4:4:4, 4:2:2 and 4:2:0 apart.", "4:2:0: left and middle both turn purple. 4:2:2: only the left turns purple.");
        Still("chroma-edge", "chroma-edge", "Colour edges and thin colour lines", "Colour bleeding and lines from 1 to 9 pixels thick.", "Edges are straight, and the thick lines keep their full colour.");
        group = "Geometry";
        Still("geometry", "crosshatch-circle", "Circles and crosshatch", "Aspect ratio, stretch and centring.", "Circles are round and all four corner circles are complete.");
        Still("crosshatch", "crosshatch", "Crosshatch", "Scaling errors and projector line-up.", "All squares are equal, and lines have the same thickness everywhere.");
        Still("dots", "dots", "Dot grid", "Focus and convergence on projectors and LED walls.", "Every dot is round and white with no colour fringe.");
        Still("border", "border-1px", "Pixel-exact border", "Cropping and overscan. The outer frame is one pixel of white.", "The white line touches all four edges. If one is missing, that side is cropped.");
        Still("safe-areas", "safe-areas", "Safe areas", "Action safe (93 % and 90 %) and title safe (80 %) markers.", "See which frame the display cuts to.");
        Still("centre-cut", "centre-cut", "4:3, 1:1 and 9:16 cut markers", "Framing for old TVs and for social crops.", "Yellow is 4:3, cyan is square and magenta is vertical.");
        Still("quadrants", "quadrants", "Four quadrants", "Multiviewer and wall mapping: red, green, blue, yellow.", "Red is top left, green top right, blue bottom left, yellow bottom right.");
        Still("checker-64", "checker-64", "64-pixel checkerboard", "Block alignment and scaling with large squares.", "All squares are the same size.");
        Still("checker-ansi", "checker-ansi", "ANSI 4×4 checkerboard", "Display contrast and light spill between bright and dark areas.", "Dark squares stay dark next to white ones.");
        group = "Codec and SDI stress stills";
        Still("checker-8", "checker-8", "8-pixel checkerboard, on the grid", "Squares that line up with codec blocks: the easy case.", "Compare with the off-grid version. A big difference means the encoder is short of bits.");
        Still("checker-8off", "checker-8off", "8-pixel checkerboard, off the grid", "The same squares shifted by 4 pixels, so every codec block has an edge in it.", "Edges stay sharp. Ringing around the squares means too few bits.");
        Still("patho-check", "patho-check", "SDI check field (both halves)", "The RP 178 / RP 198 values that are hardest for long SDI cables after the far-end decoder. The top stresses the equaliser and the bottom the clock recovery.", "No sparkles, dropouts or lines at the SDI output.", new() { Chroma = "422", Depth = 10, Codec = "hevc", Profile = "main422-10", Label = false });
        Still("patho-eq", "patho-eq", "SDI equaliser stress (magenta)", "Full field of the equaliser stress value.", "A steady magenta-grey picture for ten minutes without a sparkle.", new() { Chroma = "422", Depth = 10, Codec = "hevc", Profile = "main422-10", Label = false });
        Still("patho-pll", "patho-pll", "SDI PLL stress (grey)", "Full field of the clock-recovery stress value.", "A steady dark grey picture with no dropouts.", new() { Chroma = "422", Depth = 10, Codec = "hevc", Profile = "main422-10", Label = false });
        group = "Flat fields";
        foreach (var (id, nm, w, k) in new[] {
            ("black", "Black", "Black level, hum, noise and stuck pixels. Also checks that a black alarm goes off.", "Pure, even black. A monitoring system should raise its black alarm."),
            ("white", "White 100 %", "White level, dust and panel evenness.", "Even white with no tint."),
            ("gray50", "Grey 50 %", "Panel evenness and hum bars.", "Even grey, with no rolling bands."),
            ("gray18", "Grey 18 %", "Dark-area evenness, where LED walls show module differences.", "No visible panels or stripes."),
            ("red", "Red 100 %", "Red purity.", "Pure, even red."), ("green", "Green 100 %", "Green purity.", "Pure, even green."), ("blue", "Blue 100 %", "Blue purity.", "Pure, even blue."),
            ("cyan", "Cyan 100 %", "Two channels together: green and blue.", "Even cyan."), ("magenta", "Magenta 100 %", "Two channels together: red and blue.", "Even magenta."), ("yellow", "Yellow 100 %", "Two channels together: red and green.", "Even yellow.") })
            Still("field-" + id, "f-" + id, nm, w, k);
        Still("window-10", "window-10", "10 % white window", "Peak brightness with a small bright area, where HDR and LED displays are brightest.", "Measure the light level in the window. Compare it with 25 % and 50 %.");
        Still("window-25", "window-25", "25 % white window", "Brightness limiting with a medium area.", "If it is dimmer than the 10 % window, the display is limiting power.");
        Still("window-50", "window-50", "50 % white window", "Brightness limiting with a large area.", "If it is dimmer still, the limiter is strong.");
        Still("needle", "needle", "Needle dot on black", "One tiny white dot. A path that denoises heavily can remove it completely.", "The dot is still there in the exact centre.");

        // =============================================================== MOTION
        Cat("motion"); group = "Smoothness";
        Vid("motion-chart", "Moving test chart", g => g.Move, "General motion: moving boxes, counters and gradients.", "Smooth movement, no freezes and no repeated frames.");
        Vid("pan-slow", "Slow pan", g => g.Still("colorchecker") + $",scroll=h={N(2.0 / g.W)}", "A 2-pixel-per-frame pan, the speed where judder is most visible.", "Steady movement, with no hops.");
        Vid("pan-fast", "Fast pan", g => g.Still("studio") + $",scroll=h={N(24.0 / g.W)}", "A 24-pixel-per-frame pan. It loads motion estimation and shows display blur.", "No blocks or tearing while it moves.");
        Vid("roll-v", "Vertical roll", g => g.Still("crosshatch-circle") + $",scroll=v={N(4.0 / g.H)}", "Vertical movement, which shows interlacing mistakes and tearing.", "Horizontal lines stay whole. A break across the picture is tearing.");
        Vid("diagonal", "Diagonal scroll", g => g.Still("checker-64") + $",scroll=h={N(6.0 / g.W)}:v={N(4.0 / g.H)}", "Movement in both directions at once.", "Squares keep their edges.");
        Vid("judder", "Judder bar", g => $"{g.Flat("0x181828")}[a];color=c=white:s={g.W / 60}x{g.H * 6 / 10}:r={g.R},format={g.Fmt}[b];[a][b]overlay=x='mod(n*{Math.Max(2, g.W / 240)},W)':y=H*0.2:format=auto,{g.Text("Every hop is the same size", "(w-tw)/2", "h*0.86", .035, "0xb0b0d0")}", "One bar that moves the same distance every frame. A repeated or lost frame shows as a hitch.", "Perfectly even movement. A regular hitch means a frame-rate conversion in the path.");
        Vid("ball", "Bouncing ball", g => { int d = g.H / 7 / 2 * 2; return $"{g.Still("crosshatch")},lutyuv=y=val/3[a];color=c=0xffb040:s={d}x{d}:r={g.R},format=yuva420p,geq=lum='lum(X,Y)':cb='cb(X,Y)':cr='cr(X,Y)':a='255*lt(hypot(X-W/2,Y-H/2),W/2)',trim=end_frame=1,loop=-1:1,settb=expr=1/({g.R}),setpts=N[b];[a][b]overlay=x='abs(mod(t*W/4,2*(W-w))-(W-w))':y='(H-h)*(1-abs(sin(t*2.2)))':format=auto"; }, "Changing speed and direction over a fine grid.", "A round ball with clean edges and a smooth path.");
        Vid("rotate", "Rotating star", g => g.Still("siemens") + ",rotate=a=t*0.5:c=gray", "Rotation: every block moves in a different direction, so motion prediction fails.", "Spokes stay sharp near the edge.");
        Vid("zoom", "Zoom in and out", g => $"{g.Still("colorchecker")},zoompan=z='1.5+0.45*sin(on/{N(g.Fps * 2)}*PI)':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s={g.W}x{g.H}:fps={g.R}", "Zooming, which most codecs predict badly.", "Patch edges stay clean during the zoom.");
        Vid("zone-moving", "Moving zone plate", g => g.Src($"zoneplate={g.Size}:precision=10:kx2={260 * 1920 / g.W}:ky2={260 * 1920 / g.W}:kt=12"), "Every frequency, in motion. The hardest synthetic picture for scalers and deinterlacers.", "One set of moving circles. Extra sets mean scaling or deinterlacing.");
        group = "Cuts and fades";
        string Cuts(Graph g, double sec) => $"{g.Still("studio")}[a];{g.Still("bars75")}[b];{g.Still("crosshatch-circle")}[c];{g.Still("colorchecker")}[d];[a][b]overlay=enable='eq(mod(floor(t/{N(sec)}+0.001),4),1)':format=auto[e];[e][c]overlay=enable='eq(mod(floor(t/{N(sec)}+0.001),4),2)':format=auto[f];[f][d]overlay=enable='eq(mod(floor(t/{N(sec)}+0.001),4),3)':format=auto";
        Vid("cuts-2s", "Cut every 2 seconds", g => Cuts(g, 2), "Normal scene cuts.", "The first frame after each cut is clean.");
        Vid("cuts-fast", "Cut every quarter second", g => Cuts(g, .25), "Rapid cuts, like a trailer or a music video.", "No blocky frames after the cuts.", warn: "Fast cuts");
        Vid("fade-black", "Fade to and from black", g => $"{g.Still("studio")}[a];{g.Black}[b];[b]format=yuva420p,trim=end_frame=1,loop=-1:1,settb=expr=1/({g.R}),setpts=N[c];[a]format=yuv420p,eq=brightness='-0.5+0.5*cos(t*PI/2)':contrast='0.5+0.5*cos(t*PI/2)':eval=frame[d];[c]nullsink;[d]null", "Slow fades, which often break into blocks near black.", "Even darkening, with no blocks in the last half second.");
        Vid("dissolve", "Cross-dissolve", g => $"{g.Still("colorchecker")}[a];{g.Still("studio")}[b];[a][b]blend=all_expr='A*(0.5+0.5*cos(T*PI/2))+B*(0.5-0.5*cos(T*PI/2))'", "Mixing two pictures. The bitrate goes up while nothing moves.", "A smooth mix, no pumping.");
        Vid("flash-frames", "Single white frames", g => $"{g.Still("studio")},{g.Box(0, 0, 1, 1, "white", $"eq(mod(n,{g.P * 2}),{g.P})")}", "One white frame every two seconds, like a camera flash.", "The flash is one frame long and the next picture is clean.", warn: "Flashing picture");
        Vid("strobe", "Strobe, 5 per second", g => $"{g.Flat("0x202020")},{g.Box(.1, .1, .8, .8, "white", "lt(mod(t,0.2),0.1)")}", "The heaviest brightness change for encoder and display.", "Even flashing with no dim or doubled flashes.", warn: "Strong flashing. Don't show this to an audience: it can trigger seizures.");
        Vid("black-gaps", "Black gaps", g => $"{g.Move},{g.Box(0, 0, 1, 1, "black", "lt(mod(t,10),0.5)")}", "Half a second of black every ten seconds. Checks black detectors and their hold time.", "A black alarm set to 1 s or longer stays quiet.");
        Vid("freeze-gaps", "Freeze every 10 s", g => $"{g.Move},setpts='if(lt(mod(T,10),3),(floor(T/10)*10)/TB,PTS)',fps={g.R},settb=expr=1/({g.R}),setpts=N", "The picture stands still for about 3 of every 10 seconds, while the strip and the sound go on.", "A freeze alarm set to 2 s goes off. One set to 5 s stays quiet.");
        group = "Moving textures";
        Vid("mandelbrot", "Fractal zoom", g => g.Src($"mandelbrot={g.Size}:maxiter=200:end_scale=0.01:end_pts=600"), "Endless new detail with smooth colour.", "Fine detail holds while it zooms.");
        Vid("life", "Swarm", g => g.Src($"life=s={g.W / 8}x{g.H / 8}:r={g.R}:ratio=0.35:mold=20:death_color=0x203060:life_color=0xffe080:mold_color=0x601040:seed=5,scale={g.W}:{g.H}:flags=neighbor"), "Hundreds of small shapes that change without a pattern, like confetti or a crowd.", "Shapes stay square with no smearing.");
        Vid("plasma", "Slow colour clouds", g => g.Src($"gradients={g.Size}:n=5:seed=4:speed=0.02:c0=0x102040:c1=0x804020:c2=0x206040:c3=0x502060:c4=0x204080"), "Soft moving gradients, the worst case for banding.", "Colours blend without visible contour lines.");
        Vid("frame-count", "Big frame counter", g => $"{g.Flat("0x101020")},{g.Text("%{n}", "(w-tw)/2", "h*0.30", .30, "white", "IBMPlexMono-Regular", live: true)},{g.Clock("(w-tw)/2", "h*0.68", .10, "0xffd060")}", "A frame number to film with a phone or read off a recording, to count lost frames by eye.", "The number goes up by one every frame.");
        Vid("scene-default", "Motion with sync panel", g => g.Scene(), "The all-round picture used under the stream, load and network tests.", "Movement is smooth, and the beep falls with the flash.", beep: true);

        // =============================================================== GRAPHICS
        Cat("graphics"); group = "On-air graphics";
        string Lower(Graph g, string bg, string? alpha = null) => $"{g.Still("studio")},{g.Box(.06, .74, .52, .10, bg)},{g.Box(.06, .74, .008, .10, "0xffb040")},{g.Text("Alex Morgan", "w*0.085", "h*0.755", .042)},{g.Text("Reporter, City Hall", "w*0.085", "h*0.803", .026, "0xd0d4f0", "Inter-Regular")}";
        Vid("lower-third", "Lower third", g => Lower(g, "0x182050@0.85"), "A see-through name strap over a picture.", "Text edges are clean and the strap is even.");
        Vid("lower-third-anim", "Lower third, sliding in and out", g => $"{g.Still("studio")}[a];color=c=0x182050:s={g.W / 2 / 2 * 2}x{g.H / 10 / 2 * 2}:r={g.R},{g.Text("Alex Morgan", "w*0.04", "h*0.14", .042)},{g.Text("Reporter, City Hall", "w*0.04", "h*0.62", .026, "0xd0d4f0", "Inter-Regular")},format={g.Fmt}[b];[a][b]overlay=x='-w+(w+W*0.06)*min(1,max(0,min(mod(t,6)*2,(5-mod(t,6))*2)))':y=H*0.74:format=auto", "The strap slides in, holds and slides out.", "No blocks behind the moving edge.");
        Vid("ticker", "News ticker", g => $"{g.Still("studio")},{g.Box(0, .90, 1, .07, "0x101840")},{g.Text("SI Signal Generator ticker test  •  The text should move evenly and stay sharp  •  0123456789  •  The quick brown fox jumps over the lazy dog  •  ", $"w-mod(t*{g.W / 8},w+tw)", "h*0.915", .036)}", "A crawl along the bottom at an eighth of the picture width per second.", "Even movement and readable letters. Wobble means frame-rate conversion.");
        Vid("ticker-fast", "Double ticker, both directions", g => $"{g.Still("studio")},{g.Box(0, .08, 1, .07, "0x401018")},{g.Text("FAST TICKER  •  LEFT TO RIGHT  •  9876543210  •  FAST TICKER  •  LEFT TO RIGHT  •  ", $"-tw+mod(t*{g.W / 4},w+tw)", "h*0.095", .036)},{g.Box(0, .90, 1, .07, "0x101840")},{g.Text("FAST TICKER  •  RIGHT TO LEFT  •  0123456789  •  FAST TICKER  •  RIGHT TO LEFT  •  ", $"w-mod(t*{g.W / 4},w+tw)", "h*0.915", .036)}", "Two fast crawls in opposite directions.", "Both stay readable, with no tearing.");
        Vid("credits", "Credit roll", g => $"{g.Black},{g.Text(string.Join("\n", Enumerable.Range(1, 24).Select(i => new[] { "Director", "Camera", "Sound", "Graphics", "Editor", "Technical Director" }[i % 6] + "    Name Surname " + i)), "(w-tw)/2", $"h-mod(t*{g.H / 6},h+th)", .045, extra: "line_spacing=14")}", "White text rolling up over black, where interlacing and compression show quickly.", "Letters keep their shape. Shimmer means interlacing.");
        Vid("bug", "Corner logo", g => $"{g.Move},{g.Box(.86, .07, .09, .10, "white@0.35")},{g.Text("SI", "w*0.905-tw/2", "h*0.12-th/2", .07, "white@0.8", "BaiJamjuree-SemiBold")}", "A see-through station logo over motion.", "The logo stays steady while the picture behind it moves.");
        Vid("scoreboard", "Score bug with clock", g => $"{g.Still("studio")},{g.Box(.05, .12, .47, .07, "0x101018@0.9")},{g.Box(.05, .12, .01, .07, "0xe03030")},{g.Box(.20, .12, .01, .07, "0x3060e0")},{g.Text("HOME 21", "w*0.07", "h*0.14", .034)},{g.Text("AWAY 17", "w*0.22", "h*0.14", .034)},{g.Text("%{pts:hms}", "w*0.37", "h*0.141", .030, "0xffd060", "IBMPlexMono-Regular", live: true)}", "Small changing digits, as in a sports score bug.", "Tenths and hundredths of a second are readable.");
        Vid("fullscreen-text", "Full-screen text", g => $"{g.Still("graph-grad")},{g.Text("Weather Tonight", "w*0.08", "h*0.14", .080, "white", "BaiJamjuree-SemiBold")},{g.Text("Partly cloudy, with a light wind from the west.\nLow of 12 degrees by the coast, 8 inland.\n\nTomorrow: sunny spells, turning cooler after noon.\nHigh of 19 degrees.", "w*0.08", "h*0.32", .045, "0xe8eaff", "Inter-Regular", "line_spacing=16")}", "A normal text page on a gradient.", "No halo around the letters, and the background is smooth.");
        Vid("breaking", "Fast animated banner", g => $"{g.Still("studio")}[a];color=c=0xc01020:s={g.W}x{g.H / 6 / 2 * 2}:r={g.R},{g.Text("BREAKING NEWS", "(w-tw)/2", "(h-th)/2", .09, "white", "BaiJamjuree-SemiBold")},format={g.Fmt}[b];[a][b]overlay=x='if(lt(mod(t,4),0.4),W-W*mod(t,4)/0.4,if(gt(mod(t,4),3.6),-W*(mod(t,4)-3.6)/0.4,0))':y=H*0.4:format=auto", "A large red banner that wipes across in under half a second.", "Red edges stay clean during the wipe.");
        group = "Fine detail";
        Vid("text-sizes", "Text at 8 sizes", g => { var a = new List<string> { g.Still("graph-grad") }; double[] s = { .012, .015, .018, .022, .028, .036, .046, .060 }; double y = .13; foreach (var k in s) { a.Add(g.Text($"{(int)Math.Round(g.H * k)} px  The quick brown fox jumps over 13 lazy dogs", "w*0.06", $"h*{N(y)}", k, "white", "Inter-Regular")); y += k * 1.9 + .012; } return string.Join(",", a); }, "Finds the smallest text that survives the encoder.", "Read down from the top. The first line you can read is the smallest usable size.");
        Vid("text-colors", "Coloured text on colour", g => { var a = new List<string> { g.Still("graph-redblue") }; var c = new[] { "red", "0xff4040", "yellow", "cyan", "magenta", "0x00ff00", "white" }; for (int i = 0; i < c.Length; i++) a.Add(g.Text("Coloured text on blue 0123456789", "(w-tw)/2", $"h*{N(.14 + .11 * i)}", .055, c[i])); return string.Join(",", a); }, "Red on blue is the worst case for 4:2:0 colour.", "Yellow, cyan and white are sharp. Red looks soft on any 4:2:0 path, which is normal.");
        Vid("thin-lines", "Thin lines and slopes", g => g.Still("graph-thin"), "Lines from 1 to 8 pixels in white and red, plus fine slopes.", "The 1-pixel line is still there, and slopes have no stairs.");
        Vid("table", "Election-style table", g => { var a = new List<string> { g.Still("graph-table") }; string[] r = { "District            Party A    Party B    Counted", "North Valley          48.2 %     45.1 %      92 %", "Harbour               51.7 %     44.0 %      88 %", "Old Town              39.9 %     55.6 %     100 %", "East Side             47.0 %     47.3 %      76 %", "Lakeshore             52.4 %     41.8 %      95 %", "Airport               44.6 %     50.2 %      81 %", "University            36.1 %     58.8 %     100 %", "Hillside              49.5 %     46.9 %      67 %" }; for (int i = 0; i < 9; i++) a.Add(g.Text(r[i], "w*0.095", $"h*{N(.143 + .085 * i)}", .030, "white", "IBMPlexMono-Regular")); return string.Join(",", a); }, "Rows of small numbers on shaded lines.", "Every digit is readable: tell the 8, 6 and 0 apart.");
        Vid("chart", "Bar chart", g => $"{g.Still("graph-chart")},{g.Text("Monthly totals", "w*0.06", "h*0.12", .05)}", "Flat colours with sharp edges, as in business graphics.", "Flat areas are flat, with no mosquito noise near the edges.");
        Vid("gradient-plate", "Gradient background", g => g.Still("graph-grad"), "The dark blue gradient used behind most graphics.", "No visible bands across the picture.");
        Vid("slides", "Slides with still pages", g => Cuts(g, 5), "A slide show: nothing moves for 5 seconds, then everything changes.", "Each page sharpens within a second.");
        group = "Slates";
        Vid("slate", "ID slate with clock", g => $"{g.Still("bars75w75")},{g.Box(.12, .28, .76, .46, "0x101020@0.92")},{g.Text(g.S.Station == "" ? "TEST SIGNAL" : g.S.Station, "(w-tw)/2", "h*0.33", .10, "white", "BaiJamjuree-SemiBold")},{g.Text($"{g.W}x{g.H}  {g.Fps:0.##} fps  {g.S.Codec.ToUpperInvariant()}  {g.S.Kbps / 1000.0:0.#} Mb/s", "(w-tw)/2", "h*0.48", .04, "0xb0b4e0")},{g.Clock("(w-tw)/2", "h*0.58", .10, "0xffd060")}", "Line-up slate with your station name, format and running time code. Set the name in Settings.", "The far end reads your name back to you.");
        Vid("tech-diff", "Technical difficulties card", g => $"{g.Still("graph-grad")},{g.Text("We'll be right back", "(w-tw)/2", "h*0.40", .09, "white", "BaiJamjuree-SemiBold")},{g.Text("Please stand by", "(w-tw)/2", "h*0.54", .045, "0xb0b4e0")}", "A holding card you can really use.", "It looks good at low bitrates.");

        // =============================================================== AUDIO
        Cat("audio");
        TestDef Aud(string id, string name, Func<Graph, AudioSpec> a, string what, string look, ChanExpect[]? ex = null, Override? ov = null, string? warn = null)
        {
            var t = Add(id, name, what, look); t.Audio = a; t.Channels = ex; t.Over = ov; t.Warn = warn;
            t.Video = g => $"{g.Flat("0x16152a")},{g.Text("AUDIO TEST", "(w-tw)/2", "h*0.30", .05, "0xff8cf0", "BaiJamjuree-SemiBold")},{g.Text(name, "(w-tw)/2", "h*0.42", .085, "white", "BaiJamjuree-SemiBold")},{g.Text(look, "(w-tw)/2", "h*0.60", .026, "0xb0b4e0", "Inter-Regular")},{g.Clock("(w-tw)/2", "h*0.76", .05, "0x8084b0")}";
            return t;
        }
        group = "Line-up";
        Aud("tone-1k", "1 kHz tone at line-up level", Tones.Tone(1000), "Sets the level through the whole path. The level is in Settings (-20 dBFS SMPTE, -18 dBFS EBU).", "The far end reads exactly your line-up level on both channels.", Tones.Stereo(1000));
        Aud("tone-1k-pip", "1 kHz with left identification", Tones.LineUp, "Stereo line-up. The left side breaks for a quarter second every 3 seconds.", "The breaks are on the left meter only.", Tones.Stereo(1000));
        Aud("tone-1k-24", "1 kHz at -24 dBFS", Tones.Tone(1000, -24), "The reference for US loudness-based plants.", "Meters read -24.", Tones.Stereo(1000, -24));
        Aud("tone-1k-10", "1 kHz at -10 dBFS", Tones.Tone(1000, -10), "A loud, legal tone. Shows a compressor or limiter in the path.", "Exactly 10 dB louder than the -20 tone. If it is less, something is compressing.", Tones.Stereo(1000, -10), warn: "Loud");
        Aud("tone-1k-0", "1 kHz at -0.1 dBFS (full scale)", Tones.Tone(1000, -.1), "The top of the scale. Any gain in the path will clip it.", "A clean tone. Rasp means clipping.", Tones.Stereo(1000, -.1), warn: "Very loud: turn speakers down");
        Aud("tone-1k-60", "1 kHz at -60 dBFS", Tones.Tone(1000, -60), "Very quiet sound. Gates and noise reduction can remove it.", "The tone is still there and steady.", Tones.Stereo(1000, -60));
        group = "Channels";
        Aud("glits", "GLITS stereo ident", Tones.Glits, "BBC-style line-up: one break on the left, then two on the right, every 4 seconds.", "One break = left. Two breaks = right.", Tones.Stereo(1000));
        Aud("chan-stereo", "Stereo ident: 400 Hz left, 500 Hz right", g => Tones.Ident(g, "stereo", new double[] { 400, 500 }), "A different note on each side, so the far-end check can spot swapped or mono channels.", "Lower note left, higher note right.", new[] { new ChanExpect("L", 400, double.NaN), new ChanExpect("R", 500, double.NaN) });
        Aud("left-only", "Left only", g => Tones.Expr(Tones.Sin(1000, g.S.LineUp), "0"), "Leakage from left to right.", "The right meter shows nothing.", new[] { new ChanExpect("L", 1000, double.NaN), new ChanExpect("R", 0, -90) });
        Aud("right-only", "Right only", g => Tones.Expr("0", Tones.Sin(1000, g.S.LineUp)), "Leakage from right to left.", "The left meter shows nothing.", new[] { new ChanExpect("L", 0, -90), new ChanExpect("R", 1000, double.NaN) });
        Aud("polarity", "One side inverted", g => Tones.Expr(Tones.Sin(1000, g.S.LineUp), "-1*" + Tones.Sin(1000, g.S.LineUp)), "Left and right are opposite. In mono they cancel to silence.", "The phase meter reads -1. A mono speaker goes quiet.", Tones.Stereo(1000));
        Aud("pan", "Pan left to right", g => Tones.Expr($"{Tones.Sin(500, g.S.LineUp)}*cos(PI/4*(1-cos(t*PI/4)))", $"{Tones.Sin(500, g.S.LineUp)}*sin(PI/4*(1-cos(t*PI/4)))"), "A tone that moves from left to right and back every 8 seconds.", "Smooth movement with no jump and no dip in the middle.");
        Aud("mono", "Mono track", g => AudioSpec.Of("mono", Tones.Sin(1000, g.S.LineUp)), "A true one-channel track, which some decoders play on one side only.", "Sound on both speakers.", new[] { new ChanExpect("M", 1000, double.NaN) }, new() { AudioKbps = 96 });
        Aud("chan-51", "5.1 ident, one note per channel", g => Tones.Ident(g, "5.1", Tones.Freq51), "Six channels at once with six different notes. The far-end check finds swapped or missing ones.", "L 400, R 500, C 600, LFE 60, Ls 800, Rs 900 Hz.", Tones.Expect(Tones.Names51, Tones.Freq51), new() { AudioKbps = 384 });
        Aud("chan-51-walk", "5.1 walk-round", g => Tones.Round(g, "5.1", Tones.Freq51), "One channel after another, one second each: L, R, C, LFE, Ls, Rs.", "Follow it round the room.", null, new() { AudioKbps = 384 });
        Aud("blits", "5.1 line-up (BLITS order)", Tones.Blits, "Each channel in turn, then stereo ident, then all channels together. The order follows EBU Tech 3304.", "Six single notes in the right places, then both parts complete.", null, new() { AudioKbps = 384 });
        Aud("chan-51-ac3", "5.1 ident in Dolby Digital", g => Tones.Ident(g, "5.1", Tones.Freq51), "The same six notes in AC-3, as US broadcast uses.", "The receiver shows Dolby Digital 5.1.", Tones.Expect(Tones.Names51, Tones.Freq51), new() { AudioCodec = "ac3", AudioKbps = 448 });
        Aud("chan-71", "7.1 ident, one note per channel", g => Tones.Ident(g, "7.1", Tones.Freq71), "Eight channels in one AAC track.", "Eight different notes on eight meters.", Tones.Expect(Tones.Names71, Tones.Freq71), new() { AudioCodec = "aac", AudioKbps = 512 });
        Aud("tracks-4", "4 stereo tracks", g => Tones.Pairs(g, 4), "Four separate stereo tracks with their own notes, for languages or stems.", "All four tracks arrive, in order. Tracks after the first are often dropped.", new[] { new ChanExpect("L", 400, double.NaN), new ChanExpect("R", 500, double.NaN) });
        Aud("tracks-8", "8 stereo tracks (16 channels)", g => Tones.Pairs(g, 8), "Sixteen channels, the full embedded audio of an SDI signal.", "All eight tracks arrive, in order.", new[] { new ChanExpect("L", 400, double.NaN), new ChanExpect("R", 500, double.NaN) }, new() { AudioKbps = 128 });
        group = "Loudness and peaks";
        foreach (var (lv, nm) in new[] { (-23.0, "EBU R 128"), (-24.0, "ATSC A/85"), (-16.0, "podcasts and mobile"), (-14.0, "music streaming") })
            Aud($"lufs{lv:0}", $"{lv:0} LUFS reference tone", Tones.Tone(1000, lv), $"A tone that measures {lv:0} LUFS, the target for {nm}.", $"A loudness meter settles on {lv:0.0} within 0.1.", Tones.Stereo(1000, lv));
        Aud("true-peak", "True-peak trap", Tones.Both($"{N(Tones.Amp(-3.01))}*1.0*(2*mod(floor((n+1)/2),2)-1)*-1"), "Samples at -3 dBFS whose real peak lies between them at about 0 dBTP.", "A sample-peak meter reads -3. A true-peak meter reads close to 0.", null, new() { AudioCodec = "s302m" }, "Loud");
        Aud("ladder", "Level ladder, -60 to 0 dBFS", Tones.Ladder, "The level rises 6 dB every second. Shows compressors, limiters and gates.", "Eleven equal steps on the meter.", null, null, "Ends at full scale");
        Aud("dynamic", "Loud and quiet passages", Tones.Both($"sin(2*PI*600*t)*if(lt(mod(t,10),5),{N(Tones.Amp(-40))},{N(Tones.Amp(-12))})"), "Five seconds quiet, five seconds loud. Shows automatic gain riding.", "The jump is 28 dB every time, with no slow creep.");
        group = "Frequency and distortion";
        Aud("sweep", "Sweep, 20 Hz to 20 kHz", Tones.Sweep, "Frequency response in 20 seconds.", "Steady level all the way up. A drop near 16 kHz is the audio codec.");
        Aud("thirds", "Third-octave steps", Tones.Thirds, "Thirty-one notes from 20 Hz to 20 kHz, one per second.", "Each step has the same level.");
        foreach (var (f, k) in new[] { (50.0, "Low end and hum filters."), (100.0, "Bass response, used with 1 kHz and 10 kHz for a three-point check."), (400.0, "The film line-up frequency."), (10000.0, "Treble response."), (15000.0, "The top of FM and many broadcast paths.") })
            Aud($"tone-{f:0}", f >= 1000 ? $"{f / 1000:0} kHz tone" : $"{f:0} Hz tone", Tones.Tone(f), k, "The level is within 1 dB of the 1 kHz tone.", Tones.Stereo(f));
        Aud("imd", "Two-tone distortion (19 + 20 kHz)", Tones.Both($"{N(Tones.Amp(-16))}*(sin(2*PI*19000*t)+sin(2*PI*20000*t))/2"), "Two notes you can hardly hear. Distortion adds a clear 1 kHz whistle.", "Near silence. A 1 kHz whistle means distortion.", null, new() { AudioCodec = "s302m" });
        Aud("pink", "Pink noise", Tones.Noise("pink", -12), "Speaker level and response. It has equal energy per octave.", "It sounds even, like a waterfall.");
        Aud("pink-wide", "Pink noise, different on each side", Tones.Noise("pink", -12, false), "Stereo width and mono fold-down.", "It fills the space between the speakers. It moves to the centre if the path is mono.");
        Aud("white", "White noise", Tones.Noise("white", -20), "Treble-heavy noise. It is the hardest sound for an audio codec.", "A steady hiss, with no bubbling.");
        Aud("lfe", "LFE channel only", g => AudioSpec.Of("5.1", "0", "0", "0", Tones.Sin(50, g.S.LineUp + 6), "0", "0"), "50 Hz on the subwoofer channel and nothing anywhere else.", "Only the subwoofer plays.", null, new() { AudioKbps = 384 });
        group = "Dropouts and alarms";
        Aud("silence", "Digital silence", Tones.Silent, "Checks silence alarms, and noise added by the path.", "Meters show nothing and the silence alarm goes off.");
        Aud("dropout-10", "10 ms dropouts", Tones.Both($"{Tones.Sin(1000, -20)}*gte(mod(t,2),0.01)"), "A 10 ms hole every 2 seconds, like a lost audio packet.", "You hear a small tick each time. Your monitoring should count them.");
        Aud("dropout-200", "200 ms dropouts", Tones.Both($"{Tones.Sin(1000, -20)}*gte(mod(t,4),0.2)"), "A clear hole every 4 seconds.", "Alarms set to 1 s or longer stay quiet.");
        Aud("silence-alarm", "10 s tone, 10 s silence", Tones.Both($"{Tones.Sin(1000, -20)}*lt(mod(t,20),10)"), "Long silences for setting silence-alarm timing.", "The alarm goes off and clears again each time.");
        Aud("clicks", "Clicks", Tones.Both($"{Tones.Sin(440, -26)}+0.5*eq(mod(n,48000),0)"), "One single-sample click per second on top of a tone.", "Click detectors count one per second.");
        Aud("bursts", "Tone bursts", Tones.Both($"{N(Tones.Amp(-12))}*sin(2*PI*1000*t)*lt(mod(t,0.5),0.05)"), "50 ms bursts twice a second. Shows how fast meters and gates react.", "Every burst starts and stops cleanly.");
        Aud("speech-like", "Speech-like noise", g => new AudioSpec().Chain("stereo", "anoisesrc=color=pink:amplitude=0.5:sample_rate=48000:seed=11,highpass=f=150,lowpass=f=4000,volume='0.15+0.85*pow(abs(sin(t*7)*sin(t*1.3)),2)':eval=frame,aformat=channel_layouts=mono,pan=stereo|c0=c0|c1=c0"), "Noise with the rhythm of talking, for gates, ducking and automatic mixers.", "Syllables come and go, with no pumping in the pauses.");
        Aud("audio-only", "Audio with no picture", Tones.LineUp, "A stream with no video at all, as for radio or commentary.", "The receiver plays the tone, even with no picture.", Tones.Stereo(1000), new() { Codec = "none" });

        // =============================================================== SYNC
        Cat("sync"); group = "Lip sync";
        TestDef Syn(string id, string name, double ms, string what, string look, Override? ov = null, double ppm = 0, Func<Graph, string>? v = null)
        {
            var t = Add(id, name, what, look); t.SyncMs = ms; t.SyncPpm = ppm; t.Over = ov;
            t.Audio = Tones.BeepAt(ms, ppm);
            t.Video = v ?? (g => $"{g.Flat("0x16152a")},{g.SyncPanel(.30, .46)}");
            return t;
        }
        Syn("sync-basic", "Flash and beep", 0, "The basic lip-sync test. A flash and a beep every second, and a ruler that shows the error in milliseconds.", "Where the marker is when you hear the beep is the error. Or run the far-end check for the exact figure.");
        Syn("sync-motion", "Flash and beep over motion", 0, "The same with a busy picture, so the encoder works as it would on air.", "Same result as the plain version. If it differs, the encoder delay changes with content.", null, 0, g => g.Scene());
        Syn("sync-clap", "Clapper", 0, "A closing clapper that shuts exactly with the beep, for people who don't trust flashes.", "The sticks touch as you hear the clap.", null, 0, g => { int k = g.Next; string ang = $"0.45*min(1,abs(mod(t+{N(g.Period / 2)}+0.0005,{N(g.Period)})-{N(g.Period / 2)})*3)"; int w = g.W * 5 / 10 / 2 * 2, h = g.H / 20 / 2 * 2; return $"{g.Flat("0x202038")},{g.Box(.25, .52, .50, .34, "0x101018")},{g.Text("SYNC", "(w-tw)/2", "h*0.62", .12, "white", "BaiJamjuree-SemiBold")},{g.Box(.25, .46, .50, .05, "0xe8e8f0")}[cb{k}];color=c=0xe8e8f0:s={w}x{h}:r={g.R},format=yuva420p,pad={w * 2}:{w * 2}:{w}:{w - h}:color=black@0,rotate=a='-({ang})':c=none:ow=iw:oh=ih[cs{k}];[cb{k}][cs{k}]overlay=x={g.W / 4}-{w}:y={(int)(g.H * .46)}-{w}:format=auto,{g.Box(.80, .10, .12, .14, "white", g.FlashOn)}"; });
        Syn("sync-countdown", "Countdown leader with 2-pop", 0, "A 10-second film-style countdown that repeats.", "The beep and the flash come together on every number.", null, 0, g => $"{g.Flat("0x303038")},{g.Box(.4995, 0, .001, 1, "0x707078")},{g.Box(0, .4995, 1, .002, "0x707078")},{g.Text($"%{{eif:10-mod(floor(t/{N(g.Period)}+0.001),10):d}}", "(w-tw)/2", "(h-th)/2", .45, "white", "BaiJamjuree-SemiBold", live: true)},{g.Box(.80, .10, .12, .14, "white", g.FlashOn)}");
        Syn("sync-5994", "Sync at 59.94 fps", 0, "Lip sync at double the frame rate, where the measurement is twice as fine.", "Same offset as at 29.97.", new() { Fps = "60000/1001" });
        Syn("sync-25", "Sync at 25 fps", 0, "Lip sync in the European frame rate.", "Same offset as your normal rate.", new() { Fps = "25" });
        Syn("sync-2398", "Sync at 23.98 fps", 0, "Lip sync in the film frame rate, where 3:2 conversion often adds an offset.", "Same offset as your normal rate.", new() { Fps = "24000/1001" });
        group = "Known errors";
        foreach (var ms in new[] { 20, 45, 100, 250, 500 }) Syn($"sync-late-{ms}", $"Sound {ms} ms late", ms, $"A deliberate error of {ms} ms, to prove your sync meter reads right" + (ms == 45 ? ". It is just past the usual broadcast limit." : ms == 100 ? ". Most viewers notice it." : "."), $"Your meter reads {ms} ms late.");
        foreach (var ms in new[] { 20, 45, 100, 250, 500 }) Syn($"sync-early-{ms}", $"Sound {ms} ms early", -ms, $"Sound comes {ms} ms before the picture" + (ms == 20 ? ". People notice early sound much sooner than late sound." : "."), $"Your meter reads {ms} ms early.");
        group = "Drift";
        Syn("drift-100", "Audio clock 100 ppm fast", 0, "The sound clock runs slightly fast, like gear without a common reference. The error grows by 6 ms a minute.", "After 10 minutes the sound is 60 ms early, unless the receiver corrects it.", null, 100);
        Syn("drift-1000", "Audio clock 1000 ppm fast", 0, "The classic 1.000 / 1.001 mistake between 30 and 29.97. The error grows by 60 ms a minute.", "Sound is visibly off after two minutes.", null, 1000);
        Syn("drift-slow", "Audio clock 1000 ppm slow", 0, "The same mistake in the other direction.", "The sound falls behind by 60 ms a minute.", null, -1000);
        group = "Delay";
        Syn("latency", "Glass-to-glass delay clock", 0, "A large running clock. Film the sending and the receiving screen together and subtract the two times.", "The difference between the two clocks is your total delay. The far-end check measures it too when both computers' clocks agree.", null, 0, g => $"{g.Flat("0x101020")},{g.Text(@"%{localtime:%H\:%M\:%S.%3N}", "(w-tw)/2", "h*0.30", .20, "white", "IBMPlexMono-Regular", live: true)},{g.Box(.40, .62, .20, .22, "0x303050")},{g.Box(.40, .62, .20, .22, "white", g.FlashOn)}");

        // =============================================================== STREAM
        Cat("stream");
        TestDef Str(string id, string name, string what, string look, Override? ov = null)
        { var t = Add(id, name, what, look); t.Video = g => g.Scene(); t.Audio = Tones.Beep; t.SyncMs = 0; t.Over = ov; return t; }
        group = "Codecs";
        Str("h264-baseline", "H.264 Baseline", "The simplest H.264, for old set-top boxes and phones.", "It plays. If only this one plays, the decoder is very old.", new() { Codec = "h264", Profile = "baseline", BFrames = 0, Depth = 8, Chroma = "420" });
        Str("h264-main", "H.264 Main", "The common middle ground.", "It plays normally.", new() { Codec = "h264", Profile = "main", BFrames = 2, Depth = 8, Chroma = "420" });
        Str("h264-high", "H.264 High with B-frames", "The normal broadcast profile, with 3 B-frames.", "It plays normally. Jumping back and forth means the decoder mishandles B-frames.", new() { Codec = "h264", Profile = "high", BFrames = 3, Depth = 8, Chroma = "420" });
        Str("h264-high10", "H.264 High 10", "10-bit H.264. Many hardware decoders refuse it.", "It plays, or the decoder says it's not supported.", new() { Codec = "h264", Profile = "high10", Depth = 10, Chroma = "420" });
        Str("h264-422", "H.264 High 4:2:2, 10-bit", "The contribution profile used between broadcasters.", "It plays with clean red and blue edges.", new() { Codec = "h264", Profile = "high422", Depth = 10, Chroma = "422", Kbps = 15000 });
        Str("hevc-main", "HEVC Main", "8-bit HEVC.", "It plays normally.", new() { Codec = "hevc", Profile = "main", Depth = 8, Chroma = "420" });
        Str("hevc-main10", "HEVC Main 10", "10-bit HEVC, the base for HDR and UHD.", "It plays normally.", new() { Codec = "hevc", Profile = "main10", Depth = 10, Chroma = "420" });
        Str("hevc-422", "HEVC Main 4:2:2 10", "HEVC for contribution.", "It plays, or the decoder says it's not supported.", new() { Codec = "hevc", Profile = "main422-10", Depth = 10, Chroma = "422", Kbps = 12000 });
        Str("mpeg2", "MPEG-2 at 18 Mb/s", "MPEG-2 video, as in ATSC 1.0 and older DVB.", "It plays normally.", new() { Codec = "mpeg2", Kbps = 18000, Depth = 8, Chroma = "420", GopSec = .5 });
        group = "Picture structure";
        Str("gop-intra", "Every frame a keyframe", "Intra-only video. Any frame can be joined or recovered at once.", "Picture appears immediately on joining.", new() { GopSec = 0, BFrames = 0, Kbps = 20000 });
        Str("gop-half", "Keyframe every half second", "Fast joining and fast recovery after loss.", "Join the stream: picture in well under a second.", new() { GopSec = .5 });
        Str("gop-4", "Keyframe every 4 seconds", "A normal web setting.", "Joining takes up to 4 seconds.", new() { GopSec = 4 });
        Str("gop-10", "Keyframe every 10 seconds", "Very long gaps. One lost packet can spoil the picture for 10 seconds.", "Joining takes up to 10 seconds. Some receivers give up.", new() { GopSec = 10 });
        Str("intra-refresh", "Rolling refresh, no keyframes", "Low-latency encoders refresh a stripe at a time instead of sending keyframes.", "The picture builds up within a second or two of joining. Some decoders never start.", new() { Codec = "h264", GopSec = 1, BFrames = 0, VArgs = "-x264-params intra-refresh=1" });
        Str("slices", "8 slices per frame", "Pictures cut into slices, as low-latency hardware encoders do.", "No visible lines between slices.", new() { Codec = "h264", VArgs = "-slices 8" });
        Str("open-gop", "Open GOP", "Keyframes that depend on the group before them. Splicers and packagers often stumble here.", "It plays normally, with no glitch after joining.", new() { Codec = "h264", BFrames = 3, GopSec = 1, VArgs = "-x264-params open-gop=1" });
        Str("refs", "Many B-frames and reference frames", "8 B-frames and 6 references, which fill the decoder's memory.", "Movement is smooth.", new() { Codec = "h264", BFrames = 8, VArgs = "-refs 6" });
        Str("low-delay", "Low-delay stream", "No B-frames and no look-ahead: the lowest encoder delay.", "Compare the measured delay with the B-frame tests.", new() { BFrames = 0, VArgs = "-tune zerolatency" });
        group = "Frame rate and size";
        foreach (var (id, f, nm) in new[] { ("2398", "24000/1001", "23.98"), ("24", "24", "24"), ("25", "25", "25"), ("2997", "30000/1001", "29.97"), ("30", "30", "30"), ("50", "50", "50"), ("5994", "60000/1001", "59.94"), ("60", "60", "60") })
            Str("fps-" + id, $"{nm} frames per second", $"The {nm} fps rate, end to end.", $"The receiver reports {nm}, and the far-end check finds no repeated frames.", new() { Fps = f });
        Str("1080i5994", "1080i 59.94, top field first", "Interlaced HD, still used on many channels.", "Movement is smooth and has no comb teeth.", new() { Size = "1920x1080", Fps = "30000/1001", Scan = "tff", Codec = "h264", Chroma = "420", Depth = 8 });
        Str("1080i50", "1080i 50, top field first", "European interlaced HD.", "Movement is smooth and has no comb teeth.", new() { Size = "1920x1080", Fps = "25", Scan = "tff", Codec = "h264", Chroma = "420", Depth = 8 });
        Str("480i", "480i 59.94, bottom field first", "SD interlaced in the DV field order. A receiver that assumes top-first will stutter.", "Smooth movement. Back-and-forth jitter means the field order was ignored.", new() { Size = "720x480", Fps = "30000/1001", Scan = "bff", Codec = "mpeg2", Kbps = 5000, Chroma = "420", Depth = 8 });
        foreach (var (s, nm, kb) in new[] { ("3840x2160", "UHD 2160p", 25000), ("1920x1080", "1080p", 8000), ("1280x720", "720p", 5000), ("960x540", "540p", 2500), ("720x576", "576p", 2500), ("640x360", "360p", 1000) })
            Str("size-" + s.Split('x')[1], nm, $"A {s} picture.", $"The receiver reports {s} and the picture fills the frame.", new() { Size = s, Kbps = kb });
        Str("size-vertical", "Vertical 1080×1920", "A 9:16 picture for social feeds.", "Upright and not stretched.", new() { Size = "1080x1920" });
        group = "Audio formats";
        foreach (var (c, id, nm, kb, k) in new[] { ("aac", "aac-64", "AAC at 64 kb/s", 64, "Low-rate AAC."), ("aac", "aac-320", "AAC at 320 kb/s", 320, "High-rate AAC."), ("mp2", "mp2", "MPEG Layer II, 256 kb/s", 256, "The traditional DVB and contribution audio codec."), ("ac3", "ac3", "Dolby Digital stereo", 192, "AC-3, the US broadcast codec."), ("eac3", "eac3", "Dolby Digital Plus stereo", 192, "E-AC-3, used by many streaming services."), ("opus", "opus", "Opus in a transport stream", 128, "Opus, common in WebRTC and new in SRT. Many receivers don't know it."), ("s302m", "s302m", "Uncompressed PCM (SMPTE 302M)", 0, "Uncompressed audio, used for contribution and Dolby E.") })
            Str("audio-" + id, nm, k, "Sound plays in sync. Silence means the receiver doesn't support this codec.", new() { AudioCodec = c, AudioKbps = kb > 0 ? kb : null });
        Str("audio-441", "44.1 kHz audio", "The CD sample rate, which upsets gear that expects 48 kHz.", "The pitch is right and there are no clicks.", new() { AudioCodec = "aac", AudioRate = 44100 });
        Str("no-audio", "Picture with no audio track", "A stream without sound. Some receivers wait for audio forever.", "The picture plays anyway.", new() { AudioCodec = "none" }).SyncMs = null;
        group = "Captions and cues";
        foreach (var (id, nm, k) in new[] { ("popon", "Pop-on captions (CC1)", "CEA-608 captions that appear a block at a time, as in films."), ("rollup", "Roll-up captions (CC1)", "CEA-608 captions that scroll up, as in live news."), ("painton", "Paint-on captions (CC1)", "CEA-608 captions that write themselves on screen."), ("cc3", "Second-language captions (CC3)", "Captions in field 2, which are often lost in conversion."), ("dense", "Fast captions (CC1)", "Captions that change every second, close to the data limit.") })
        { var t = Str("cc-" + id, nm, k, "Turn on captions: the lines are readable and complete, with no missing letters.", new() { Codec = "h264" }); t.Captions = id; }
        Str("scte35", "SCTE-35 ad cue every 20 s", "A splice cue for a 10-second break, sent every 20 seconds with a 4-second warning.", "The ad server or the packager logs a cue every 20 seconds.").Fault = new() { Kind = "scte35", Every = 20 };
        group = "Transport stream";
        Str("cbr-mux", "Constant-rate transport stream", "Null packets fill the stream to a steady 12 Mb/s, as modulators need.", "The receiver reports a constant 12 Mb/s.").Load = new() { Mbps = new[] { 12.0 }, StepSec = 60 };
        Str("vbr", "Variable bitrate", "The bitrate follows the picture.", "Playback is steady although the rate moves.", new() { Cbr = false });
        Str("ts-pts-wrap", "Timestamp rollover", "Transport stream clocks return to zero every 26.5 hours. This stream reaches that point after about 20 seconds.", "Nothing visible happens 20 seconds after the start. A freeze or black means the receiver can't run for more than a day.", new() { TsOffset = 95443.7177 - 20 });
        TestDef Flt(string id, string name, string kind, double every, double amount, string what, string look, bool hard = false)
        { var t = Str(id, name, what, look); t.Fault = new() { Kind = kind, Every = every, Amount = amount }; t.Hard = hard; t.Warn = hard ? "Causes visible errors" : null; return t; }
        Flt("ts-drop-1", "Lose one packet every 5 s", "drop", 5, 1, "One missing transport packet, before SRT. SRT can't repair this one.", "A small glitch every 5 seconds, and one continuity error in monitoring.", true);
        Flt("ts-drop-50", "Lose 50 packets every 10 s", "drop", 10, 50, "A real gap, like a router dropping a burst.", "A visible break, then full recovery within a keyframe.", true);
        Flt("ts-cc", "Continuity counter errors only", "cc", 5, 1, "The counter jumps but no data is missing.", "Monitoring counts errors while the picture stays perfect.");
        Flt("ts-corrupt", "Corrupted payload", "corrupt", 5, 3, "Three packets with damaged contents every 5 seconds.", "Brief blocks or clicks, then recovery.", true);
        Flt("ts-tei", "Transport error flags", "tei", 5, 5, "Packets marked as faulty, as a satellite receiver does with a weak signal.", "The decoder skips them. Monitoring counts them.", true);
        Flt("ts-nopat", "PAT and PMT missing for 3 s", "nopat", 15, 3, "The programme tables vanish for 3 seconds. Receivers that are already playing should carry on.", "No change in the picture. Monitoring raises a PAT error.");
        Flt("ts-pmtver", "PMT version changes", "pmtver", 10, 1, "The programme table says it has changed, although it hasn't. Many decoders restart.", "At most a very short glitch every 10 seconds.");
        Flt("ts-pcr-jitter", "Clock jitter of ±5 ms", "pcrjit", 0, 5, "The stream clock shakes far beyond the 500 ns limit.", "Picture and sound stay steady. Clicks or hue changes mean poor clock recovery.");
        Flt("ts-pcr-loss", "Clock missing for 2 s", "nopcr", 15, 2, "No PCR for 2 seconds. The standard allows 0.1 seconds.", "Playback carries on.");
        Flt("ts-jump", "Timestamps jump by 10 s", "ptsjump", 20, 10, "All clocks jump forward by 10 seconds, like a badly made splice.", "Recovers within a second, and stays in sync.", true);
        Flt("ts-unknown-pid", "Unknown data packets", "junk", 0, 200, "200 extra packets a second on a PID nobody announced.", "Ignored completely.");
        Flt("ts-burst", "Data in bursts", "burst", 0, 500, "The stream comes in lumps, twice a second, like a badly paced encoder.", "Smooth playback if the receive buffer is over half a second.");
        Flt("ts-stall", "Stream stops for 2 s", "stall", 15, 2, "Nothing is sent for 2 seconds, then the backlog comes at once.", "The receiver keeps the connection and catches up.", true);
        Str("pkt-small", "One transport packet per SRT packet", "188-byte packets, which means seven times as many of them.", "It plays the same. A weak router or firewall may struggle.", new() { PktSize = 188 });

        // =============================================================== LOAD
        Cat("load");
        TestDef Lod(string id, string name, Func<Graph, string>? v, string what, string look, Override? ov = null, double[]? steps = null, double step = 10, bool smooth = false)
        { var t = Str(id, name, what, look, ov); if (v != null) t.Video = v; if (steps != null) t.Load = new() { Mbps = steps, StepSec = step, Smooth = smooth }; return t; }
        string Panel(Graph g, string src) => $"{src},{g.SyncPanel(.66, .26)}";
        group = "Hard pictures";
        Lod("noise", "Full-screen noise", g => Panel(g, $"{g.Flat("gray")},noise=alls=90:allf=t+u"), "Every pixel changes in every frame. Nothing is harder to encode.", "The picture gets blocky, but no frames are lost. Watch CPU load at the encoder and the decoder.");
        Lod("noise-half", "Half noise, half still", g => Panel(g, $"{g.Flat("gray")},noise=alls=90:allf=t+u[nz];{g.Still("colorchecker")}[cc];[nz][cc]overlay=x=W/2:format=auto"), "One half steals bits from the other. Tests rate control.", "The still half stays clean.");
        Lod("grain", "Film grain", g => Panel(g, g.Still("studio") + ",noise=alls=14:allf=t+u"), "Light grain over a normal picture, as from a camera in low light.", "Grain survives, or turns to soft blur at low bitrates.");
        Lod("dark-noise", "Dark noisy scene", g => Panel(g, g.Still("ramp-dark") + ",noise=alls=8:allf=t"), "A dark stage with camera noise. Blocks show up here first.", "Shadows have no large moving blocks.");
        Lod("noise-bursts", "Noise bursts", g => Panel(g, $"{g.Still("studio")},noise=alls=90:allf=t+u:enable='lt(mod(t,4),1)'"), "One second of noise, three seconds of a still. Shows whether the encoder keeps to its peak rate.", "The bitrate peak stays under your limit, and the picture recovers quickly.");
        Lod("cuts-noise", "New random picture every frame", g => Panel(g, g.Src($"nullsrc=s={g.W / 8}x{g.H / 8}:r={g.R},format=yuv420p,noise=alls=100:allf=t,scale={g.W}:{g.H}:flags=neighbor")), "A scene cut on every frame, so prediction never helps.", "It plays without lost frames.", null);
        Lod("detail-pan", "Fast pan over fine detail", g => Panel(g, g.Still("zone") + $",scroll=h={N(18.0 / g.W)}:v={N(5.0 / g.H)}"), "Fine circles moving fast, close to a panning shot over a crowd.", "Movement stays smooth, even if the detail softens.");
        Lod("uhd60", "UHD at 59.94 fps", null, "Four times the pixels at double the rate. It needs a graphics-card encoder on most computers.", "No lost frames. If the sender can't keep up, the Send page says so.", new() { Size = "3840x2160", Fps = "60000/1001", Kbps = 40000, Codec = "hevc" });
        Lod("hd60-hevc", "1080p59.94 HEVC 10-bit", null, "A demanding but realistic HD format.", "No lost frames.", new() { Size = "1920x1080", Fps = "60000/1001", Codec = "hevc", Profile = "main10", Depth = 10, Kbps = 12000 });
        group = "Bitrate";
        Lod("rate-tiny", "Tiny stream, 300 kb/s", null, "The bottom end: what you have left on a bad phone link.", "Picture and sound still play.", new() { Size = "640x360", Kbps = 250, AudioKbps = 48 });
        foreach (var r in new[] { 10, 20, 50, 80 }) Lod($"rate-{r}", $"Steady {r} Mb/s", null, $"The link carries {r} Mb/s without a break. Null packets fill what the picture doesn't need.", "No loss in the SRT statistics over five minutes.", new() { Kbps = Math.Min(8000, r * 500) }, new[] { (double)r }, 60);
        Lod("stairs-low", "Bitrate staircase, 2 to 12 Mb/s", null, "Goes up 2 Mb/s every 10 seconds. For venue internet and bonded links.", "Note the step where loss starts. Use no more than 75 % of it on air.", new() { Kbps = 1500 }, new double[] { 2, 4, 6, 8, 10, 12 });
        Lod("stairs-high", "Bitrate staircase, 10 to 80 Mb/s", null, "Goes up 10 Mb/s every 10 seconds. For fibre and studio links.", "Note the step where loss starts.", new() { Kbps = 5000 }, new double[] { 10, 20, 30, 40, 50, 60, 70, 80 });
        Lod("pulses", "Bitrate pulses, 4 and 24 Mb/s", null, "Switches between low and high every 5 seconds, like several channels sharing one link.", "No loss at the moments when it jumps.", new() { Kbps = 3000 }, new double[] { 4, 24 }, 5);
        Lod("rate-wave", "Slow bitrate wave", null, "Rises and falls smoothly between 3 and 15 Mb/s.", "Receiver graphs follow a smooth wave.", new() { Kbps = 2000 }, new double[] { 3, 15 }, 15, true);
        group = "Many streams and long runs";
        foreach (var c in new[] { 2, 4, 8, 16 }) Lod($"multi-{c}", $"{c} streams at once", null, $"{c} copies on {c} ports in a row, starting at your port. Loads gateways and servers.", $"All {c} streams connect and none loses packets.", new() { Copies = c, Kbps = c > 4 ? 4000 : 6000 });
        Lod("reconnect", "Reconnect every 20 s", null, "Drops the connection and comes back, over and over.", "The far end picks the stream up again within a few seconds each time, and doesn't slow down after an hour.").ReconnectEvery = 20;
        Lod("reconnect-fast", "Reconnect every 5 s", null, "The same, much faster. Finds servers that keep dead connections open.", "No \"stream already in use\" errors.").ReconnectEvery = 5;
        Lod("soak", "24-hour run", null, "The normal picture and sound for a day or more. Leave it running and check again tomorrow.", "Lip sync, delay and memory use are the same at the end as at the start.");
        Lod("soak-still", "Long still picture", g => Panel(g, g.Still("rp219")), "Bars for hours. Shows clock drift and slow leaks with almost no load.", "Zero lost frames over the whole run.");

        // =============================================================== NETWORK
        Cat("network");
        TestDef Net(string id, string name, NetSim n, string what, string look, bool hard = false, Override? ov = null)
        { var t = Str(id, name, what, look, ov); t.Net = n; t.Hard = hard; return t; }
        group = "Packet loss";
        foreach (var (l, h, k) in new[] { (.1, false, "A good internet line."), (.5, false, "A normal internet line."), (1.0, false, "A busy internet line."), (2.0, false, "A poor line."), (5.0, false, "A bad line, or crowded Wi-Fi."), (10.0, false, "Severe loss. SRT can still repair it with enough latency and spare bandwidth."), (20.0, true, "Extreme loss, near the limit of what SRT can repair.") })
            Net($"loss-{N(l).Replace('.', '_')}", $"{N(l)} % packet loss", new() { Loss = l }, k, h ? "Glitches are likely. Raise the latency and see whether they stop." : "The picture stays perfect while the retransmission count goes up.", h);
        Net("loss-burst-5", "Bursts of 5 lost packets", new() { Loss = 1, Burst = 5 }, "Loss in small groups, as real networks do it.", "No glitches at 4 times the round-trip time or more.");
        Net("loss-burst-50", "Bursts of 50 lost packets", new() { Loss = 2, Burst = 50 }, "Long bursts, like a Wi-Fi hand-over.", "No glitches with enough latency.");
        Net("loss-oneway", "5 % loss, outgoing only", new() { Loss = 5, OneWay = true }, "Loss on the way out while replies come back clean.", "Repairs work faster than with loss both ways.");
        Net("loss-ramp", "Loss rising from 0 to 20 %", new() { Loss = 20, Ramp = 60 }, "Loss climbs for a minute, then starts over. Finds the breaking point of your settings.", "Note the loss figure when the first glitch comes.", true);
        group = "Delay and jitter";
        foreach (var (d, h, k) in new[] { (10, false, "Within a region: about 20 ms round trip."), (40, false, "Across a continent: about 80 ms round trip."), (75, false, "Across the Atlantic: about 150 ms round trip."), (150, true, "To the far side of the world: about 300 ms round trip. 200 ms of latency isn't enough here."), (300, true, "Satellite: about 600 ms round trip.") })
            Net($"delay-{d}", $"{d} ms delay each way", new() { Delay = d }, k, "The round-trip time in the statistics is about twice this. Set the latency to 4 times the round trip.", h);
        foreach (var (j, h) in new[] { (10, false), (30, false), (80, false) })
            Net($"jitter-{j}", $"±{j} ms jitter", new() { Delay = j + 5, Jitter = j }, j < 20 ? "Light jitter, as on home internet." : j < 50 ? "Clear jitter, as on 4G." : "Heavy jitter, as on a crowded phone cell.", "Playback stays smooth: SRT puts the timing right again.", h);
        Net("delay-ramp", "Delay rising to 200 ms", new() { Delay = 200, Ramp = 60 }, "The path gets slower and slower for a minute, like a filling router buffer.", "The picture is fine until the delay gets near your latency setting.", true);
        Net("reorder", "10 % of packets out of order", new() { Delay = 10, Reorder = 10 }, "Packets overtake each other, as on bonded links.", "No glitches. Some unneeded retransmissions are normal.");
        Net("dup", "5 % duplicated packets", new() { Dup = 5 }, "Some packets come twice.", "No effect at all.");
        group = "Outages and limits";
        foreach (var (o, h) in new[] { (.05, false), (.5, true), (2.0, true), (4.0, true), (10.0, true) })
            Net($"outage-{N(o).Replace('.', '_')}", o < 1 ? $"{o * 1000:0} ms outage every 15 s" : $"{o:0} s outage every {(o > 5 ? 40 : 20)} s", new() { OutLen = o, OutEvery = o < 1 ? 15 : o > 5 ? 40 : 20 }, o < .1 ? "A short break that SRT should hide completely." : o < 3 ? "The link goes away but SRT stays connected." : o < 5 ? "Close to SRT's 5-second limit for giving up." : "Long enough that SRT drops the connection. Both ends must reconnect by themselves.", o < .1 ? "Nothing visible." : "The picture comes back by itself. Time how long it takes.", h);
        Net("cap-ok", "20 Mb/s limit", new() { Kbps = 20000 }, "A link with enough room for the stream and its repairs.", "No loss.", false, new() { Kbps = 8000 });
        Net("cap-tight", "10 Mb/s limit for an 8 Mb/s stream", new() { Kbps = 10000, Loss = .5 }, "Barely enough room, with some loss to repair.", "The delay goes up during repairs, but the picture holds.", true, new() { Kbps = 8000 });
        Net("cap-under", "6 Mb/s limit for an 8 Mb/s stream", new() { Kbps = 6000 }, "The link is too small. Shows what failure looks like in the statistics.", "Loss and retransmissions climb and the picture breaks. Lower the bitrate to cure it.", true, new() { Kbps = 8000 });
        Net("mtu", "Large packets blocked", new() { Mtu = 1300 }, "Some tunnels and VPNs drop full-size packets. The connection works but no picture gets through.", "It connects, then nothing. Set the packet size to 1128 in Settings and it works.", true);
        Net("mtu-ok", "Large packets blocked, small packets sent", new() { Mtu = 1300 }, "The cure for the test above: six transport packets in each SRT packet instead of seven.", "The picture is normal.", false, new() { PktSize = 1128 });
        group = "Real-life links";
        Net("life-fibre", "Office fibre", new() { Delay = 8, Jitter = 1, Loss = .02 }, "A well-run business line.", "Perfect with 120 ms of latency.");
        Net("life-home", "Home cable internet", new() { Delay = 18, Jitter = 6, Loss = .2, Burst = 3 }, "A normal home upload.", "Perfect with 200 ms of latency.");
        Net("life-hotel", "Hotel Wi-Fi", new() { Delay = 30, Jitter = 25, Loss = 2, Burst = 8, Kbps = 12000 }, "Shared Wi-Fi in the evening.", "Needs 400 ms of latency or more.", true);
        Net("life-lte", "4G in a crowd", new() { Delay = 45, Jitter = 40, Loss = 1.5, Burst = 10, Kbps = 10000, OutLen = .3, OutEvery = 25 }, "A phone uplink at a stadium.", "Needs 1000 ms of latency. Short breaks are likely with less.", true);
        Net("life-5g", "5G on the move", new() { Delay = 20, Jitter = 15, Loss = .5, Burst = 15, OutLen = .15, OutEvery = 12 }, "Fast, with short breaks when it changes cells.", "Needs 500 ms of latency.", true);
        Net("life-sat", "Geostationary satellite", new() { Delay = 290, Jitter = 5, Loss = .3, Burst = 5 }, "A VSAT truck.", "Needs 2500 ms of latency.", true);
        Net("life-leo", "Low-orbit satellite", new() { Delay = 25, Jitter = 12, Loss = .6, Burst = 12, OutLen = .25, OutEvery = 15 }, "A low-orbit service, with a short break when it changes satellites every 15 seconds.", "Needs 600 ms of latency.", true);
        Net("life-world", "Long-haul public internet", new() { Delay = 120, Jitter = 15, Loss = 1, Burst = 4 }, "Between continents with no managed network.", "Needs 1000 ms of latency.", true);
        return L;
    }

    /// <summary>Ready-made runs for the Auto run page.</summary>
    public static readonly (string id, string name, string blurb, double sec, string[] tests)[] Runs =
    {
        ("quick", "Quick line check", "Bars, tone, lip sync, channels and motion. Two minutes before every show.", 20, new[] { "bars-rp219", "tone-1k", "sync-motion", "chan-stereo", "motion-chart", "h264-high" }),
        ("picture", "Full picture check", "Levels, colour, resolution, geometry and banding.", 15, new[] { "bars-rp219", "matrix", "ramp-full", "near-black", "near-white", "steps-11", "multiburst", "zone", "chroma-420", "geometry", "border", "ramp-shallow", "colorchecker", "excursion" }),
        ("sound", "Full sound check", "Line-up, channel order, loudness, response and gaps.", 15, new[] { "tone-1k", "chan-stereo", "polarity", "left-only", "right-only", "lufs-23", "lufs-24", "tone-100", "tone-10000", "ladder", "chan-51", "tracks-4", "mono" }),
        ("formats", "What can this receiver play?", "Every codec, frame rate and audio format in turn.", 15, new[] { "h264-baseline", "h264-high", "h264-high10", "h264-422", "hevc-main", "hevc-main10", "hevc-422", "mpeg2", "fps-25", "fps-50", "fps-5994", "1080i5994", "size-720", "audio-mp2", "audio-ac3", "audio-eac3", "audio-opus", "audio-s302m", "audio-441", "no-audio" }),
        ("srt", "SRT link stress", "Loss, jitter, delay, reordering and short outages, from easy to hard.", 20, new[] { "loss-0_5", "loss-2", "loss-5", "loss-10", "loss-burst-5", "jitter-10", "jitter-30", "delay-40", "reorder", "dup", "outage-0_05", "life-fibre", "life-home" }),
        ("faults", "Fault recovery", "Stream faults the receiver should survive.", 25, new[] { "ts-cc", "ts-drop-1", "ts-corrupt", "ts-nopat", "ts-pmtver", "ts-pcr-jitter", "ts-pcr-loss", "ts-jump", "ts-unknown-pid", "ts-burst", "ts-stall", "ts-pts-wrap" }),
        ("load", "How much can this link carry?", "The bitrate staircase, then steady high rates.", 60, new[] { "stairs-low", "pulses", "rate-10", "rate-20", "stairs-high" }),
        ("captions", "Captions and cues", "Every caption style, then ad cues.", 25, new[] { "cc-popon", "cc-rollup", "cc-painton", "cc-cc3", "cc-dense", "scte35" }),
    };
}
