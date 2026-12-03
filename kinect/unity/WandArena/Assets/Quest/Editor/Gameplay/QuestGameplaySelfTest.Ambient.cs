using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The self test's checks of the wizard box's ambient light (QuestBoxAmbient, QuestArduino's BG, QuestBoxOutbox,
/// -quest-box-ambient): the colour's maths on synthetic screens (a dark blue night, a torch-lit amber room, the
/// crystal's teal glow, a red fire flash, a gold dawn, the dragon's flash with its white core over the grey-blue yard:
/// their hue and brightness), the weighting, the brightening, the brightness factor, the HUD's band left out, the
/// smoothing and the change threshold; BG's place in the outbox (it never delays or displaces a command, only the
/// latest goes, at most 4 a second); the switch; and the stop after "Unknown command: BG". Also the box's moments
/// polished on 24 Nov (BoxMoments: QuestArduino's schedule driven through its private handlers): the fight's 1 s rune
/// then the bar of that moment (-quest-box-health), the right code's 3 s OPEN, the help 0.5 s after the HIT, the
/// title's SHOW NONE, never OFF NOW.
/// Called from RunChecks (Ambient();), or alone: -executeMethod QuestGameplaySelfTest.RunAmbient.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The ambient light's checks alone (batch: -executeMethod QuestGameplaySelfTest.RunAmbient).</summary>
    public static void RunAmbient()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            Ambient();
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] ambient: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    private static void Ambient()
    {
        AmbientColour();
        AmbientHud();
        AmbientOutbox();
        AmbientSwitchAndStop();
        BoxMoments();
    }

    // ---------------------------------------------------------------- synthetic screens

    /// <summary>A 40 x 22 screen (the readback's size) of RGBA pixels: (fraction, colour) bands, the rest the last colour.</summary>
    private static byte[] FakeScreen(params (float share, Color32 colour)[] bands)
    {
        const int pixels = 40 * 22;
        var rgba = new byte[pixels * 4];
        int at = 0;
        for (int b = 0; b < bands.Length; b++)
        {
            int n = b == bands.Length - 1 ? pixels - at : Mathf.RoundToInt(bands[b].share * pixels);
            for (int i = 0; i < n && at < pixels; i++, at++)
            {
                rgba[at * 4] = bands[b].colour.r;
                rgba[at * 4 + 1] = bands[b].colour.g;
                rgba[at * 4 + 2] = bands[b].colour.b;
                rgba[at * 4 + 3] = 255;
            }
        }
        return rgba;
    }

    /// <summary>The HSV hue of a colour in degrees (0 red, 60 yellow, 120 green, 180 cyan, 240 blue).</summary>
    private static float Hue(Vector3 c)
    {
        Color.RGBToHSV(new Color(c.x / 255f, c.y / 255f, c.z / 255f), out float h, out _, out _);
        return h * 360f;
    }

    private static float MaxChannel(Vector3 c) => Mathf.Max(c.x, Mathf.Max(c.y, c.z));

    private static string Rgb(Vector3 c) => string.Format(CultureInfo.InvariantCulture, "({0:0} {1:0} {2:0}), hue {3:0}", c.x, c.y, c.z, Hue(c));

    private static void AmbientColour()
    {
        // ---- the pixel's weight: (0.1 + luma) x (0.05 + saturation)^3
        Check(Near(QuestBoxAmbient.Weight(0f, 0f, 0f), 0.1f * 0.05f * 0.05f * 0.05f, 1e-7f) && Near(QuestBoxAmbient.Weight(1f, 1f, 1f), 1.1f * 0.05f * 0.05f * 0.05f, 1e-7f) &&
              Near(QuestBoxAmbient.Weight(1f, 0f, 0f), (0.1f + 0.299f) * 1.05f * 1.05f * 1.05f, 1e-5f),
              "ambient: a pixel weighs (0.1 + luma) x (0.05 + saturation)^3: black 0.0000125, white 0.0001375, pure red 0.462");
        float flame = QuestBoxAmbient.Weight(1f, 0.6f, 0.2f);
        Check(flame > 100f * QuestBoxAmbient.Weight(0.05f, 0.05f, 0.06f) && flame > 1000f * QuestBoxAmbient.Weight(1f, 1f, 1f) &&
              flame > 1000f * QuestBoxAmbient.Weight(0.9f, 0.9f, 0.92f),
              "ambient: a torch's flame weighs over 100 times a dark night's pixel and over 1000 times white (the flame's core, snow, the rune circle)");
        // A grey night with a few torches comes out warm, not grey (a plain mean would be nearly grey).
        Vector3 torches = QuestBoxAmbient.Measure(FakeScreen((0.9f, new Color32(40, 40, 40, 255)), (0.1f, new Color32(255, 140, 40, 255))));
        Check(Hue(torches) > 15f && Hue(torches) < 40f && torches.z < 0.6f * torches.x,
              "ambient: a grey night with torches on a tenth of the screen comes out warm (weighted toward the lit colour): " + Rgb(torches));

        // ---- brightening and the brightness factor
        Check(Near(QuestBoxAmbient.MinBrightness, 0.30f) && Near(QuestBoxAmbient.Brightness(0f), 0.30f) && Near(QuestBoxAmbient.Brightness(0.1f), 0.30f) &&
              Near(QuestBoxAmbient.Brightness(0.2f), 0.6f) && Near(QuestBoxAmbient.Brightness(0.5f), 1f),
              "ambient: the brightness factor is clamp(mean luma x 3, 0.30, 1)");
        Vector3 dim = QuestBoxAmbient.Measure(FakeScreen((1f, new Color32(80, 40, 20, 255))));
        float dimLuma = (0.299f * 80 + 0.587f * 40 + 0.114f * 20) / 255f;
        Check(Near(dim.x, 255f * dimLuma * 3f, 0.05f) && Near(dim.y / dim.x, 0.5f, 1e-3f) && Near(dim.z / dim.x, 0.25f, 1e-3f),
              "ambient: a flat (80 40 20) screen keeps its hue and saturation, its largest channel 255 x its brightness (" + Rgb(dim) + ")");
        Vector3 darker = QuestBoxAmbient.Measure(FakeScreen((1f, new Color32(40, 20, 10, 255))));
        Check(Near(MaxChannel(darker), 0.30f * 255f, 0.05f) && Near(darker.y / darker.x, 0.5f, 1e-3f),
              "ambient: a darker flat (40 20 10) screen sits at the floor, its largest channel 0.30 x 255 = 76.5, not dark (" + Rgb(darker) + ")");
        Check(QuestBoxAmbient.Measure(FakeScreen((1f, new Color32(0, 0, 0, 255)))) == Vector3.zero && QuestBoxAmbient.Measure(new byte[0]) == Vector3.zero,
              "ambient: a black screen (the restart's fade) is black, BG 0 0 0");
        Vector3 white = QuestBoxAmbient.Measure(FakeScreen((1f, new Color32(255, 255, 255, 255))));
        Check(Near(white, new Vector3(255f, 255f, 255f), 0.01f), "ambient: a white screen is white at full brightness");

        // ---- the five places of the story (synthetic screens: hue and brightness as intended)
        Vector3 night = QuestBoxAmbient.Measure(FakeScreen((0.85f, new Color32(6, 9, 22, 255)), (0.14f, new Color32(28, 36, 62, 255)), (0.01f, new Color32(200, 205, 220, 255))));
        Vector3 amber = QuestBoxAmbient.Measure(FakeScreen((0.8f, new Color32(20, 12, 6, 255)), (0.13f, new Color32(95, 62, 34, 255)), (0.07f, new Color32(255, 170, 60, 255))));
        Vector3 teal = QuestBoxAmbient.Measure(FakeScreen((0.7f, new Color32(8, 10, 12, 255)), (0.25f, new Color32(20, 120, 110, 255)), (0.05f, new Color32(120, 255, 240, 255))));
        Vector3 fire = QuestBoxAmbient.Measure(FakeScreen((0.6f, new Color32(255, 90, 20, 255)), (0.3f, new Color32(200, 40, 10, 255)), (0.1f, new Color32(15, 8, 5, 255))));
        Vector3 dawn = QuestBoxAmbient.Measure(FakeScreen((0.5f, new Color32(255, 200, 120, 255)), (0.3f, new Color32(230, 160, 90, 255)), (0.2f, new Color32(90, 70, 50, 255))));
        Check(Hue(night) > 210f && Hue(night) < 240f && MaxChannel(night) >= 0.30f * 255f - 0.5f && MaxChannel(night) < 90f,
              "ambient: the dark blue night is a dim blue glow (hue 210-240, largest channel 76-90: 0.30-0.35 x 255): " + Rgb(night));
        Check(Hue(amber) > 22f && Hue(amber) < 40f && MaxChannel(amber) > 55f && MaxChannel(amber) < 130f,
              "ambient: the torch-lit room is amber (hue 22-40), a low glow (largest channel 55-130): " + Rgb(amber));
        Check(Hue(teal) > 165f && Hue(teal) < 190f && teal.x < 0.35f * teal.y && MaxChannel(teal) > 60f && MaxChannel(teal) < 160f,
              "ambient: the crystal's glow is teal (hue 165-190, little red), a middle glow (largest channel 60-160): " + Rgb(teal));
        Check((Hue(fire) < 20f || Hue(fire) > 350f) && Near(MaxChannel(fire), 255f, 0.5f) && fire.y < 0.45f * fire.x,
              "ambient: the fire flash is red-orange (hue under 20) at full brightness: " + Rgb(fire));
        Check(Hue(dawn) > 28f && Hue(dawn) < 45f && Near(MaxChannel(dawn), 255f, 0.5f) && dawn.z < 0.6f * dawn.x && dawn.y > 0.6f * dawn.x,
              "ambient: the dawn is gold (hue 28-45) at full brightness: " + Rgb(dawn));
        Check(MaxChannel(night) < MaxChannel(amber) && MaxChannel(amber) < MaxChannel(fire) && Near(MaxChannel(dawn), MaxChannel(fire), 0.5f),
              "ambient: a dark night is dimmer than a torch-lit room, the fire and the dawn are the brightest");

        // ---- the dragon's fire comes through (24 Nov): the flame's white-hot core, the white rune circle and the grey
        // stone do not wash its orange out to white (the old weight (0.1 + luma) x (0.3 + saturation) gave 255 191 160)
        Vector3 flash = QuestBoxAmbient.Measure(FakeScreen((0.15f, new Color32(255, 240, 225, 255)), (0.1f, new Color32(255, 120, 40, 255)),
                                                           (0.25f, new Color32(120, 120, 135, 255)), (0.5f, new Color32(40, 40, 50, 255))));
        Check(Hue(flash) > 10f && Hue(flash) < 35f && flash.z < 0.3f * flash.x && flash.y < 0.6f * flash.x && Near(MaxChannel(flash), 255f, 0.5f),
              "ambient: the dragon's breath (a white-hot core on a tenth of orange flame, white circle, grey yard) is orange (hue 10-35, blue under 0.3 x red), not white: " + Rgb(flash));
        Vector3 yard = QuestBoxAmbient.Measure(FakeScreen((0.3f, new Color32(70, 85, 120, 255)), (0.2f, new Color32(150, 150, 160, 255)), (0.5f, new Color32(30, 30, 36, 255))));
        Check(Hue(yard) > 210f && Hue(yard) < 235f && yard.x < 0.7f * yard.z,
              "ambient: the quiet moonlit yard (grey-blue sky, grey stone, dark ground) is blue (hue 210-235), so a breath's orange stands out: " + Rgb(yard));

        // ---- smoothing (time constant 0.5 s)
        Vector3 a = QuestBoxAmbient.Smooth(Vector3.zero, new Vector3(100f, 0f, 0f), 0.5f);
        Check(Near(a.x, 100f * (1f - Mathf.Exp(-1f)), 0.01f) && Near(QuestBoxAmbient.Smooth(Vector3.zero, new Vector3(100f, 0f, 0f), 0.25f).x, 39.35f, 0.01f),
              "ambient: smoothing reaches 63 % of a step after 0.5 s, 39 % after one 0.25 s sample");
        Vector3 steps = Vector3.zero;
        for (int i = 0; i < 4; i++) steps = QuestBoxAmbient.Smooth(steps, new Vector3(0f, 200f, 0f), 0.25f);
        Check(Near(steps.y, QuestBoxAmbient.Smooth(Vector3.zero, new Vector3(0f, 200f, 0f), 1f).y, 0.01f) &&
              QuestBoxAmbient.Smooth(new Vector3(5f, 6f, 7f), Vector3.zero, 0f) == new Vector3(5f, 6f, 7f),
              "ambient: four samples of 0.25 s smooth as one second does; no time, no change");

        // ---- rounding, the threshold, the command
        Check(QuestBoxAmbient.Round(new Vector3(-3f, 254.6f, 300f)) == new Vector3Int(0, 255, 255) && QuestBoxAmbient.Command(new Vector3Int(40, 60, 120)) == "BG 40 60 120" &&
              QuestBoxAmbient.Command(new Vector3Int(0, 5, 255)) == "BG 0 5 255",
              "ambient: the colour is whole numbers 0-255; the command is \"BG 40 60 120\" (no leading zeros, single spaces)");
        var last = new Vector3Int(100, 50, 20);
        Check(!QuestBoxAmbient.Changed(new Vector3Int(109, 41, 29), last, 10) && QuestBoxAmbient.Changed(new Vector3Int(110, 50, 20), last, 10) &&
              QuestBoxAmbient.Changed(new Vector3Int(100, 50, 10), last, 10) && QuestBoxAmbient.Changed(Vector3Int.zero, new Vector3Int(-1, -1, -1), 10),
              "ambient: a BG goes only when some channel changed by at least 10 (9 on every channel is no change); the first always");
        Check(!QuestArduino.WantBg(new Vector3Int(105, 50, 20), last, 1.9f) && QuestArduino.WantBg(new Vector3Int(105, 50, 20), last, 2f) &&
              QuestArduino.WantBg(new Vector3Int(100, 61, 20), last, 0.3f) && QuestArduino.BgThreshold == 10,
              "ambient: an unchanged colour is repeated 2 s after the last BG (the box forgets its background after 5 s)");
        Check(Near(QuestBoxAmbient.SampleSeconds, 0.25f) && Near(QuestBoxAmbient.SmoothSeconds, 0.5f) &&
              (QuestBoxAmbient.ShrinkWidth >> QuestBoxAmbient.ReadMip) == 40 && (QuestBoxAmbient.ShrinkHeight >> QuestBoxAmbient.ReadMip) == 22,
              "ambient: a sample every 0.25 s, read back at 40 x 22 (320 x 180, its third mip)");

        // ---- a sequence: a night, then the torch room; the sends a sampler 4 times a second would make
        var smoothed = night;
        var sent = new List<Vector3Int> { QuestBoxAmbient.Round(night) };
        for (int i = 0; i < 12; i++)
        {
            smoothed = QuestBoxAmbient.Smooth(smoothed, amber, 0.25f);
            Vector3Int c = QuestBoxAmbient.Round(smoothed);
            if (QuestBoxAmbient.Changed(c, sent[sent.Count - 1], 10)) sent.Add(c);
        }
        Vector3Int end = sent[sent.Count - 1];
        Check(sent.Count >= 3 && sent.Count <= 12 && Mathf.Abs(end.x - amber.x) < 10f && Mathf.Abs(end.y - amber.y) < 10f && Mathf.Abs(end.z - amber.z) < 10f,
              "ambient: from the night to the torch room the BGs glide over a few steps and end within 10 of the room's colour (" + sent.Count + " BGs)");
    }

    // ---------------------------------------------------------------- the HUD's band is not the scene

    /// <summary>A 40 x 22 screen in memory order: its top 'hudRows' rows a HUD card (orange on a dark panel), the rest a moonlit yard.</summary>
    private static byte[] FakeHudScreen(int hudRows, bool topRowFirst)
    {
        var rgba = new byte[40 * 22 * 4];
        for (int y = 0; y < 22; y++)
        {
            int fromTop = topRowFirst ? y : 21 - y;
            for (int x = 0; x < 40; x++)
            {
                Color32 c = fromTop < hudRows
                    ? (x < 12 ? new Color32(255, 140, 30, 255) : new Color32(30, 30, 40, 255))
                    : (x < 24 ? new Color32(70, 85, 120, 255) : x < 30 ? new Color32(150, 150, 160, 255) : new Color32(30, 30, 36, 255));
                int i = (y * 40 + x) * 4;
                rgba[i] = c.r; rgba[i + 1] = c.g; rgba[i + 2] = c.b; rgba[i + 3] = 255;
            }
        }
        return rgba;
    }

    private static void AmbientHud()
    {
        int hud = QuestBoxAmbient.HudRows;
        Check(hud == 4 && hud / 22f >= 132f / 720f - 1f / 44f && hud / 22f < 0.25f,
              "ambient HUD: the top 4 of the 22 rows (18 %) are left out: the objective card (14-132 px of 720) and the boss's bars, no more than a quarter of the screen");
        Check(QuestBoxAmbient.InHud(0, 22, 4, true) && QuestBoxAmbient.InHud(3, 22, 4, true) && !QuestBoxAmbient.InHud(4, 22, 4, true) &&
              QuestBoxAmbient.InHud(21, 22, 4, false) && QuestBoxAmbient.InHud(18, 22, 4, false) && !QuestBoxAmbient.InHud(17, 22, 4, false) &&
              !QuestBoxAmbient.InHud(0, 1, 4, true) && !QuestBoxAmbient.InHud(0, 22, 0, true),
              "ambient HUD: the band is the first rows when the top comes first in memory (Direct3D, Metal), else the last; never every row");
        Vector3 topFirst = QuestBoxAmbient.Measure(FakeHudScreen(hud, true), 40, hud, true);
        Vector3 bottomFirst = QuestBoxAmbient.Measure(FakeHudScreen(hud, false), 40, hud, false);
        Vector3 withHud = QuestBoxAmbient.Measure(FakeHudScreen(hud, true));
        Check(Hue(topFirst) > 210f && Hue(topFirst) < 235f && Near(topFirst, bottomFirst, 0.01f),
              "ambient HUD: an orange card over the moonlit yard is left out: the yard's blue (hue 210-235) whichever way up the readback lies: " + Rgb(topFirst));
        Check(Hue(withHud) > 15f && Hue(withHud) < 45f,
              "ambient HUD: counted, the same card would turn the yard orange (why it is left out): " + Rgb(withHud));
    }

    // ---------------------------------------------------------------- the outbox: BG is the lowest priority

    private static void AmbientOutbox()
    {
        var log = new List<string>();
        Action<string> send = c => log.Add(c);

        // Commands first: a BG waits while a command waits or went out in this pump.
        var box = new QuestBoxOutbox();
        box.Enqueue("FIRE");
        box.Enqueue("SHOW FIRE");
        box.OfferBg("BG 1 2 3");
        box.Pump(0f, send, send);
        Check(string.Join(",", log) == "FIRE,SHOW FIRE" && box.PendingBg == "BG 1 2 3", "ambient outbox: the commands go first, the BG waits (" + string.Join(",", log) + ")");
        box.Pump(0.016f, send, send);
        Check(string.Join(",", log) == "FIRE,SHOW FIRE,BG 1 2 3" && box.PendingBg == null, "ambient outbox: the BG goes in the next frame with nothing waiting");

        // Only the latest BG.
        log.Clear();
        box = new QuestBoxOutbox();
        box.OfferBg("BG 1 1 1");
        box.OfferBg("BG 2 2 2");
        box.Pump(0f, send, send);
        box.Pump(0.5f, send, send);
        Check(string.Join(",", log) == "BG 2 2 2", "ambient outbox: only the latest waiting BG goes out (" + string.Join(",", log) + ")");
        box.OfferBg("BG 3 3 3");
        box.Clear();
        box.Pump(1f, send, send);
        Check(log.Count == 1 && box.PendingBg == null, "ambient outbox: a restart's Clear drops the waiting BG");

        // At most 4 a second, though a new colour is offered every frame.
        var times = new List<float>();
        box = new QuestBoxOutbox();
        int frame = 0;
        for (float t = 0f; t < 5f; t += 1f / 60f, frame++)
        {
            box.OfferBg("BG " + frame + " 0 0");
            box.Pump(t, send, c => times.Add(t));
        }
        int most = 0;
        foreach (float t0 in times)
        {
            int n = 0;
            foreach (float t1 in times) if (t1 >= t0 && t1 - t0 < 1f) n++;
            most = Mathf.Max(most, n);
        }
        Check(most <= 4 && times.Count >= 19, "ambient outbox: at most 4 BGs in any second with a new colour every frame (" + times.Count + " in 5 s, at most " + most + " a second)");

        // BG fills only free room: none while 8 commands went out in the last second.
        log.Clear();
        box = new QuestBoxOutbox();
        for (int i = 0; i < 8; i++) box.Enqueue("C" + i);
        box.Pump(0f, send, send);
        box.OfferBg("BG 9 9 9");
        box.Pump(0.5f, send, send);
        bool heldBack = log.Count == 8;
        box.Pump(1.0f, send, send);
        Check(heldBack && log.Count == 9 && log[8] == "BG 9 9 9", "ambient outbox: no BG while 8 commands went out in the last second; it goes when they age out");
        Check(QuestBoxOutbox.MaySendBg(0, 0, 3, 8, 0.25f, 0.25f) && !QuestBoxOutbox.MaySendBg(1, 0, 3, 8, 1f, 0.25f) && !QuestBoxOutbox.MaySendBg(0, 1, 3, 8, 1f, 0.25f) &&
              !QuestBoxOutbox.MaySendBg(0, 0, 8, 8, 1f, 0.25f) && !QuestBoxOutbox.MaySendBg(0, 0, 0, 8, 0.2f, 0.25f),
              "ambient outbox: BG's rule: nothing waiting, nothing sent in this pump, under 8 in the last second, 0.25 s since the last BG");

        // BG never delays or displaces a command: a random minute of commands (bursts of up to 12) goes out at exactly the
        // same moments, in the same order, with and without a BG offered every frame.
        var rng = new System.Random(4721);
        var arrivals = new List<(float at, string command)>();
        for (float t = 0f; t < 60f; t += (float)rng.NextDouble() * 1.5f)
        {
            int burst = rng.Next(10) == 0 ? 6 + rng.Next(7) : 1 + rng.Next(3);
            for (int i = 0; i < burst; i++) arrivals.Add((t, "CMD" + arrivals.Count));
        }
        List<string> Play(bool withBg)
        {
            var o = new QuestBoxOutbox();
            var got = new List<string>();
            int next = 0, f = 0;
            int bgs = 0;
            for (float t = 0f; t < 70f; t += 1f / 60f, f++)
            {
                while (next < arrivals.Count && arrivals[next].at <= t) o.Enqueue(arrivals[next++].command);
                if (withBg) o.OfferBg("BG " + (f % 256) + " 0 0");
                float now = t;
                o.Pump(now, c => got.Add(c + "@" + now.ToString("0.0000", CultureInfo.InvariantCulture)), c => bgs++);
            }
            if (withBg) got.Add("bgs " + bgs);
            return got;
        }
        List<string> plain = Play(false), mixed = Play(true);
        string bgLine = mixed[mixed.Count - 1];
        mixed.RemoveAt(mixed.Count - 1);
        int bgCount = int.Parse(bgLine.Substring(4), CultureInfo.InvariantCulture);
        Check(plain.Count == arrivals.Count && string.Join("|", plain) == string.Join("|", mixed) && bgCount > 60,
              "ambient outbox: " + arrivals.Count + " commands in random bursts go out at the same moments with and without BG (" + bgCount + " BGs between them)");
    }

    // ---------------------------------------------------------------- the switch and the stop

    private static void AmbientSwitchAndStop()
    {
        QuestCommandLine.Settings s = QuestCommandLine.Parse(new[] { "x" });
        Check(s.boxAmbient == QuestBoxAmbientMode.On && !QuestCommandLine.BoxAmbientOf(s), "ambient switch: on by default, but never with the basic box");
        s = QuestCommandLine.Parse(new[] { "x", "-quest-box", "wizard" });
        Check(QuestCommandLine.BoxAmbientOf(s), "ambient switch: on with -quest-box wizard");
        s = QuestCommandLine.Parse(new[] { "x", "-quest-box", "wizard", "-quest-box-ambient", "OFF" });
        Check(s.boxAmbient == QuestBoxAmbientMode.Off && !QuestCommandLine.BoxAmbientOf(s), "ambient switch: -quest-box-ambient off turns it off");
        s = QuestCommandLine.Parse(new[] { "x", "-quest-box-ambient", "log", "-quest-box", "wizard" });
        Check(s.boxAmbient == QuestBoxAmbientMode.Log && QuestCommandLine.BoxAmbientOf(s), "ambient switch: log is on, with every BG logged");
        Check(!QuestCommandLine.BoxAmbientOf(QuestCommandLine.Parse(new[] { "x", "-quest-box-ambient", "on" })) &&
              QuestCommandLine.Parse(new[] { "x", "-quest-box-ambient", "dim" }).boxAmbient == QuestBoxAmbientMode.On &&
              QuestCommandLine.Parse(new[] { "x", "-quest-box-ambient" }).boxAmbient == QuestBoxAmbientMode.On,
              "ambient switch: on with the basic box is still nothing; an unknown or missing value keeps on");

        // The stop: an older sketch answers "Unknown command: BG ..."; the game stops sending BG for the session, logged once.
        Check(QuestArduino.RefusesBg("Unknown command: BG 40 60 120") && QuestArduino.RefusesBg("unknown command: bg 1 2 3") &&
              !QuestArduino.RefusesBg("Spell cast: BG 40 60 120") && !QuestArduino.RefusesBg("Unknown command: SHOW BAR 3") &&
              !QuestArduino.RefusesBg("") && !QuestArduino.RefusesBg(null),
              "ambient stop: only \"Unknown command: BG ...\" is a refusal (not the new sketch's \"Spell cast: BG ...\", not another unknown command)");
        int offLines = 0;
        void Count(string message, string trace, LogType type)
        {
            if (message == "[Quest] box ambient off: the sketch does not know BG") offLines++;
        }
        var go = new GameObject("SelfTestAmbientArduino");
        Application.logMessageReceived += Count;
        try
        {
            QuestArduino.ResetAmbientSession();
            QuestArduino arduino = go.AddComponent<QuestArduino>();
            bool before = !QuestArduino.AmbientRefused && !arduino.NoteReply("Spell cast: BG 40 60 120") && !QuestArduino.AmbientRefused;
            bool stopped = arduino.NoteReply("Unknown command: BG 40 60 120") && QuestArduino.AmbientRefused && !QuestArduino.AmbientOn && arduino.PendingBg == null;
            bool once = !arduino.NoteReply("Unknown command: BG 41 60 120") && offLines == 1;
            Check(before && stopped && once,
                  "ambient stop: \"Unknown command: BG\" stops BG for the session, logged once as \"[Quest] box ambient off: the sketch does not know BG\"");
            QuestArduino.ResetAmbientSession();
            Check(!QuestArduino.AmbientRefused, "ambient stop: a new session starts with BG allowed again");
        }
        finally
        {
            Application.logMessageReceived -= Count;
            QuestArduino.ResetAmbientSession();
            Object.DestroyImmediate(go);
        }
    }
    // ---------------------------------------------------------------- the box's moments (24 Nov polish)

    /// <summary>
    /// QuestArduino's schedule after its moments, driven through its private handlers (as the wizard box with
    /// -quest-box-health: QuestArduino.WizardForTest, BoxHealthForTest); "Due" moves what is due at a time into the
    /// outbox, as Update does, at a time read just before the moment (so a test that runs slowly still sees its steps).
    /// </summary>
    private static void BoxMoments()
    {
        var root = new GameObject("SelfTestBoxMoments");
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestArduino arduino = null;
        var texts = new List<string>();
        try
        {
            QuestStageRows.ApplyTo(table);
            var events = root.AddComponent<QuestEvents>();
            events.spells = table;
            QuestArduino.WizardForTest = true;
            QuestArduino.BoxHealthForTest = true;
            QuestArduino Fresh()
            {
                if (arduino != null) Object.DestroyImmediate(arduino);
                arduino = root.AddComponent<QuestArduino>();
                arduino.events = events;
                return arduino;
            }
            string Schedule() { string t = arduino.ScheduleText(Time.unscaledTime); texts.Add(t); return t; }
            string Outbox() { string t = arduino.OutboxText; texts.Add(t); return t; }
            void Due(float at) => Call(arduino, "Due", at);
            QuestCast Cast(QuestSpell spell) => new QuestCast { spell = table.For(spell), gesture = table.For(spell).gesture, confidence = 0.9f };

            // ---- (2) the right code: the team's 3 s gold OPEN plays out; the door that opens at once waits for it
            Fresh();
            Call(arduino, "OnCodeChecked", true, 0);
            Call(arduino, "OnCodeDoorOpened", "code");
            string open = Schedule();
            Check(open == "+0.00 OPEN | +3.00 OFF | +3.00 SHOW NONE" && Near(arduino.openSeconds, 3f),
                  "box: the right code's OPEN, its OFF 3 s later and the door's SHOW NONE not before (the box's 3 s gold OPEN plays out): " + open);
            Check(Near(QuestArduino.DoorShowNoneDelay(10f, 13f, 1f), 3f) && Near(QuestArduino.DoorShowNoneDelay(12f, 13f, 1f), 1f) &&
                  Near(QuestArduino.DoorShowNoneDelay(20f, 13f, 1f), 1f) && Near(QuestArduino.DoorShowNoneDelay(20f, -100f, 1f), 1f),
                  "box: the door's SHOW NONE: at the OPEN's end when it opens at once, 1 s after it opens when the player arrives later or the operator skips");
            Fresh();
            Call(arduino, "OnCodeDoorOpened", "skip");
            string skip = Schedule();
            Check(skip == "+1.00 OFF | +1.00 SHOW NONE", "box: the operator's skip (no code typed) keeps OFF and SHOW NONE 1 s after the door opens: " + skip);

            // ---- (3) the second wrong code: the HIT's red double flash (0.45 s) plays before the help's digits
            Fresh();
            events.RaiseCodeShown("4721");
            Call(arduino, "OnCodeChecked", false, 2);
            Call(arduino, "OnCodeHelp");
            string help = Schedule();
            Check(help == "+0.00 HIT | +0.50 SHOW CODE 4721" && arduino.helpAfterSeconds >= 0.45f,
                  "box: the help's SHOW CODE comes 0.5 s after the wrong code's HIT (its 0.45 s double flash is not cut): " + help);

            // ---- (5) the title ends: OFF, and on the wizard box SHOW NONE (a WIN cut short never clears the circle rune)
            Fresh();
            Call(arduino, "OnTitleEnded");
            string ended = Schedule();
            QuestArduino.WizardForTest = false;
            Fresh();
            Call(arduino, "OnTitleEnded");
            string endedBasic = Schedule();
            QuestArduino.WizardForTest = true;
            Check(ended == "+0.00 OFF | +0.00 SHOW NONE" && endedBasic == "+0.00 OFF",
                  "box: the title's end sends OFF and SHOW NONE on the wizard box (the basic box only OFF): " + ended + " / " + endedBasic);

            // ---- (1) the fight with -quest-box-health: every hit's rune 1 s, then the bar of that moment
            Fresh();
            events.RaiseStageChanged(QuestStage.DragonRage);
            events.RaiseBossHealth(1f);
            Call(arduino, "OnBossHealth", 1f);
            Due(Time.unscaledTime + 0.5f);
            Check(Outbox() == "SHOW BAR 8", "box fight: the fight's start shows the whole bar, SHOW BAR 8");
            float hitAt = Time.unscaledTime;
            Call(arduino, "OnSpellSucceeded", Cast(QuestSpell.Shield));
            string rune = Schedule();
            events.RaiseBossHealth(0.62f);                 // the hit lands in the same frame
            Call(arduino, "OnBossHealth", 0.62f);
            events.RaiseBossHealth(0.55f);                 // the slash's rebound half a second later
            Call(arduino, "OnBossHealth", 0.55f);
            string held = Schedule();
            Check(rune == "+0.00 SHIELD | +1.00 OFF | +1.00 (bar)" && held == rune,
                  "box fight: a hit sends its rune, OFF and the bar 1 s later; the health's own SHOW BAR waits for that step: " + held);
            Due(hitAt + 0.99f);
            string during = Outbox();
            Due(hitAt + 1.01f);
            string after = Outbox();
            Check(during == "SHOW BAR 8 | SHIELD" && after == "SHOW BAR 8 | SHIELD | OFF | SHOW BAR 5",
                  "box fight: the rune shows 1 s, then the bar as it is then (0.55: 5 columns, read when it goes out): " + after);
            hitAt = Time.unscaledTime;
            Call(arduino, "OnSpellSucceeded", Cast(QuestSpell.Shield));
            Due(hitAt + 1.01f);
            string again = Outbox();
            Check(again == "SHOW BAR 8 | SHIELD | OFF | SHOW BAR 5 | SHIELD | OFF | SHOW BAR 5",
                  "box fight: a hit that leaves the bar as it was still gets its bar back after the rune (the box's SHOW BAR ends the rune): " + again);
            Call(arduino, "OnBossHealth", 0.3f);
            string plain = Schedule();
            Check(plain == "+0.00 SHOW BAR 3", "box fight: a health change with no rune showing goes at once: " + plain);

            Fresh();
            events.RaiseStageChanged(QuestStage.DragonRage);
            hitAt = Time.unscaledTime;
            Call(arduino, "OnSpellSucceeded", Cast(QuestSpell.Disintegration));
            Call(arduino, "OnDragonState", QuestDragonState.Dying);
            Due(hitAt + 1.01f);
            string death = Outbox();
            Check(death == "LIGHT | OFF | SHOW NONE | OFF", "box fight: the killing hit's bar step sends nothing after the death's SHOW NONE: " + death);

            QuestArduino.BoxHealthForTest = false;
            Fresh();
            events.RaiseStageChanged(QuestStage.DragonRage);
            Call(arduino, "OnSpellSucceeded", Cast(QuestSpell.Shield));
            string noHealth = Schedule();
            QuestArduino.BoxHealthForTest = true;
            events.RaiseStageChanged(QuestStage.Barrier);
            Fresh();
            Call(arduino, "OnSpellSucceeded", Cast(QuestSpell.Disintegration));
            string outside = Schedule();
            Check(noHealth == "+0.00 SHIELD | +1.00 OFF" && outside == "+0.00 LIGHT | +1.00 OFF",
                  "box fight: no bar step without -quest-box-health or outside the fight: " + noHealth + " / " + outside);

            bool offNow = false;
            foreach (string t in texts) offNow |= t.Contains("OFF NOW");
            Check(!offNow && texts.Count >= 12, "box: no moment sends OFF NOW (older sketches answer Unknown and leave the spell lit)");
        }
        finally
        {
            QuestArduino.WizardForTest = null;
            QuestArduino.BoxHealthForTest = null;
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
        }
    }
}
