using System.Text;
using Godot;
using ParkourClasses;

// How much of a page you can read, as a pure function of (Intellect - difficulty). This is
// Intellect's first real reader. Bands, by offset:
//   <= -8   glyphs: every letter becomes a carved mark; spaces and punctuation survive, so the
//           shape of the page is visible and nothing else.
//   -7..-6  keywords only, words of 8+ letters.
//   -5      keywords only, words of 7+ letters.
//   -4..-3  keywords only, words of 6+ letters (longer than five).
//   -2..-1  words of 5+ letters; the connective tissue is still missing.
//   0..+5   full text.
//   >= +6   full text, plus the author's margin note (annotation).
// Masked words keep their length in dots, so the ruler is visible. Same input, same page: the
// glyph for a letter is a hash of the letter and its position, never RNG. The readable share is
// monotonic in offset by construction (each band keeps a superset of the band below).
public static class BookMask
{
    private const string Glyphs = "#%&@$§¶†‡";

    public enum Insight { Hidden, Hinted, Shown }

    // Wisdom reads what a page means, separately from Intellect reading what it says.
    public static Insight InsightStateFor(int wisdom, int difficulty)
        => wisdom - difficulty >= 0 ? Insight.Shown
         : wisdom - difficulty >= -4 ? Insight.Hinted
         : Insight.Hidden;

    public static bool InsightVisible(int wisdom, int difficulty)
        => InsightStateFor(wisdom, difficulty) == Insight.Shown;

    // Shortest word that survives masking at this offset; int.MaxValue means glyphs, 0 means full.
    public static int KeywordFloor(int offset) => offset switch
    {
        <= -8 => int.MaxValue,
        <= -6 => 8,
        -5 => 7,
        <= -3 => 6,
        <= -1 => 5,
        _ => 0,
    };

    public static bool Annotated(int intellect, int difficulty) => intellect - difficulty >= 6;

    public static string Mask(string text, int intellect, int difficulty)
    {
        int offset = intellect - difficulty;
        if (offset >= 6) return text + "\n— margin notes in the author's hand are legible to you —";
        if (offset >= 0) return text;
        var page = new StringBuilder(text.Length);
        if (offset <= -8)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                page.Append(char.IsLetter(c) ? Glyphs[(c * 31 + i * 7) % Glyphs.Length]
                          : char.IsDigit(c) ? '•'
                          : c);
            }
            return page.ToString();
        }
        int floor = KeywordFloor(offset);
        int wordStart = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool letter = i < text.Length && (char.IsLetter(text[i]) || text[i] == '\'');
            if (letter && wordStart < 0) wordStart = i;
            if (!letter && wordStart >= 0)
            {
                int length = i - wordStart;
                page.Append(length >= floor ? text[wordStart..i] : new string('·', length));
                wordStart = -1;
            }
            if (!letter && i < text.Length) page.Append(text[i]);
        }
        return page.ToString();
    }

    // Share of letters left readable, 0..1. For tests: monotonic in offset, 0 at -8, 1 at 0.
    public static float ReadableRatio(string text, int intellect, int difficulty)
    {
        string masked = Mask(text, intellect, difficulty);
        int letters = 0, readable = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsLetter(text[i])) continue;
            letters++;
            if (masked[i] == text[i]) readable++;
        }
        return letters == 0 ? 1f : readable / (float)letters;
    }
}

// The Library, the Intellect/Wisdom station (locked: page overlay, real short lore, one recipe,
// one warning that lies). Five graded books on pedestals; reading opens the page, masked by
// Intellect, with a Wisdom insight line under it: shown, hinted as "…?", or absent.
public partial class Library : Node3D
{
    public sealed record Book(string Title, int Difficulty, string Body, string Insight, string Annotation);

    public static readonly Book[] Books =
    [
        new("A Child's Atlas of Aralon", 4,
            "Aralon is the cozy country. The roofs are low, the ovens are always lit, and every road " +
            "eventually bends back toward somebody's grandmother. If you are lost, follow the smell of " +
            "bread. If you are still lost, sit down. Someone will find you, feed you, and point.",
            "The atlas is kind, and mostly true. It never mentions the roads that bend away.",
            "Margin note: the bread rule fails in winter, when every house smells the same."),
        new("Hearthbread and Salt Pork", 8,
            "Take two cups of coarse flour, one of warm water, a pinch of salt, and whatever patience " +
            "the day left you. Knead until the dough stops arguing. Rest it under cloth while the coals " +
            "settle. Flatten, score, bake on the hot stone nine minutes a side. Salt pork: slice thin, " +
            "fry until the edges curl, and never trust a cook who skips the resting.",
            "Nine minutes assumes Aralon stone. Ranlean iron runs hotter; check at seven.",
            "Margin note: a spoon of honey in the dough keeps it soft on the second day, for the road."),
        new("On Mana, Plainly", 12,
            "Mana is not a substance. You cannot bottle it, buy it, or weigh it, and anyone selling it " +
            "is selling the bottle. What a caster spends is their own reserve, and what the world lends " +
            "back arrives slowly, like warmth returning to cold hands. Push past your reserve and the " +
            "debt is collected from the body. That is the whole of the law; the rest is bookkeeping.",
            "The bookkeeping is where casters die. The law is plain because the exceptions are not.",
            "Margin note: 'slowly' means hours in still air, minutes where the world runs thick."),
        new("The Warning of the Ninth Bell", 16,
            "Traveler, take heart: the Ninth Bell is a friend to the weary. Ring it twice and the " +
            "wardens will come with lanterns and hot drink. The cistern beside it is sweet and safe; " +
            "every pilgrim drinks there. Rest in the bell's shadow as long as you like. Nothing in " +
            "this place has ever harmed a guest who announced themselves properly.",
            "It lies. The bell is an alarm, the wardens come armed, and the cistern is dosed to make " +
            "guests sleep. The handwriting changes after 'take heart' — this page was rewritten.",
            "Margin note: the original warning is carved under the cistern rim, where only the " +
            "already-suspicious would look."),
        new("A Ranlean Engineer's Marginalia", 20,
            "Ranlean builds upward because the ground there is spoken for. Every tower is an argument " +
            "with gravity conducted in rivets. The dronewrights say a machine should fail politely: " +
            "loudly, slowly, and away from the stairs. When a Ranlean engineer calls a thing finished, " +
            "they mean it has survived its first winter and its first committee, in that order.",
            "The order matters. Committees have killed more towers than winters.",
            "Margin note: 'fail politely' is now stamped on every Ranlean lift, including the bad ones."),
    ];

    private const float Spacing = 2.4f;
    private readonly Label3D[] _signs = new Label3D[Books.Length];
    private DemoPlayer _player;
    private CanvasLayer _overlay;
    private Label _page;
    private int _open = -1;

    public bool IsOpen => _open >= 0;
    public Vector3 BookGlobal(int i) => ToGlobal(new Vector3((i - (Books.Length - 1) * 0.5f) * Spacing, 0f, 0f));

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.4f, 0f),
            "The Library — Intellect reads, Wisdom understands\nAttack reads, aim+attack closes the page", 40, YardSign.Paint);
        var coverColors = new[]
        {
            new Color(0.55f, 0.35f, 0.25f), new Color(0.35f, 0.50f, 0.35f), new Color(0.30f, 0.40f, 0.60f),
            new Color(0.55f, 0.30f, 0.30f), new Color(0.45f, 0.35f, 0.55f),
        };
        for (int i = 0; i < Books.Length; i++)
        {
            var at = new Vector3((i - (Books.Length - 1) * 0.5f) * Spacing, 0f, 0f);
            YardSign.Pedestal(this, at, 1.05f);
            // The book itself: cover, page block, and a brass clasp, tilted toward the reader.
            var book = new Node3D { Position = at + Vector3.Up * 1.22f, Rotation = new Vector3(-0.5f, 0f, 0f) };
            AddChild(book);
            YardSign.Box(book, Vector3.Zero, new Vector3(0.52f, 0.09f, 0.68f), coverColors[i]);
            YardSign.Box(book, new Vector3(0f, 0.055f, 0f), new Vector3(0.46f, 0.03f, 0.62f), new Color(0.92f, 0.88f, 0.76f));
            YardSign.Box(book, new Vector3(0f, 0.02f, 0.36f), new Vector3(0.12f, 0.1f, 0.05f), YardSign.Brass);
            _signs[i] = YardSign.Sign(this, at + Vector3.Up * 2.05f, "", 40);
            YardSign.StandMark(this, at + new Vector3(0f, 0f, -1.6f));
        }

        // The page overlay: allowed non-diegetic, like subtitles (locked).
        _overlay = new CanvasLayer { Layer = 5, Visible = false };
        AddChild(_overlay);
        var panel = new PanelContainer
        {
            AnchorsPreset = (int)Control.LayoutPreset.Center,
            CustomMinimumSize = new Vector2(640f, 0f),
        };
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _overlay.AddChild(panel);
        _page = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _page.AddThemeFontSizeOverride("font_size", 20);
        panel.AddChild(_page);
        Refresh(_player?.Classes?.Self?.Stats);
    }

    // Signs show title and difficulty, and whether your Intellect meets it.
    public void Refresh(CharacterStats stats)
    {
        for (int i = 0; i < Books.Length; i++)
        {
            if (_signs[i] == null) continue;
            var book = Books[i];
            string mark = stats == null ? "" : stats.Intellect >= book.Difficulty ? " ✓" : " ✗";
            _signs[i].Text = $"{book.Title}\nDifficulty {book.Difficulty}{mark}";
            _signs[i].Modulate = stats == null ? Colors.White
                : stats.Intellect >= book.Difficulty ? YardSign.Pass : YardSign.Fail;
        }
    }

    public int Nearest(Vector3 globalPos, float reach)
    {
        int best = -1;
        float bestDist = reach;
        for (int i = 0; i < Books.Length; i++)
        {
            float d = globalPos.DistanceTo(BookGlobal(i));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    // Opens the page: body masked by Intellect, margin note at +6, insight line by Wisdom.
    public void Read(int i, CharacterStats stats)
    {
        if (stats == null || _overlay == null) return;
        var book = Books[i];
        _open = i;
        var page = new StringBuilder();
        page.AppendLine(book.Title);
        page.AppendLine($"Difficulty {book.Difficulty} · your Intellect {stats.Intellect}, Wisdom {stats.Wisdom}");
        page.AppendLine();
        page.AppendLine(BookMask.Mask(book.Body, stats.Intellect, book.Difficulty));
        if (BookMask.Annotated(stats.Intellect, book.Difficulty))
        {
            page.AppendLine();
            page.AppendLine(book.Annotation);
        }
        switch (BookMask.InsightStateFor(stats.Wisdom, book.Difficulty))
        {
            case BookMask.Insight.Shown:
                page.AppendLine();
                page.AppendLine($"Insight: {book.Insight}");
                break;
            case BookMask.Insight.Hinted:
                page.AppendLine();
                page.AppendLine("Insight: …?");
                break;
        }
        page.AppendLine();
        page.Append("Aim+attack closes the page.");
        _page.Text = page.ToString();
        _overlay.Visible = true;
        _player?.Flash($"Reading: {book.Title}");
    }

    public void Close()
    {
        _open = -1;
        if (_overlay != null) _overlay.Visible = false;
    }
}
