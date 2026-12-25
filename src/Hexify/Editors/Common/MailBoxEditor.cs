using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>
/// Letters held by party Pokémon and kept in the PC mailbox (Generations 2 to 5).
/// Each letter is a copy of its bytes; every edit writes it straight back where it came from.
/// </summary>
public sealed class MailBoxEditor : SaveEditor
{
    private static int _open;

    private MailDetail[] _mail = [];
    private IList<PKM> _party = [];
    private int _held;           // letters that belong to party slots (or Stadium 2's held letters)
    private int[] _types = [];   // item numbers of the letter types, in the game's own numbering
    private byte _blankVersion, _blankLanguage;
    private EntityContext Context => Sav.Context;
    private bool Stadium => Sav is SAV2Stadium;

    private static readonly int[] Types2 = [0x9E, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBC, 0xBD];
    private static readonly int[] Types3 = [121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132];
    private static readonly int[] Types45 = [137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148];

    public override Control Build()
    {
        _party = Stadium ? [] : Sav.PartyData;
        switch (Sav)
        {
            case SAV2 s:
                _mail = [.. Enumerable.Range(0, 16).Select(i => (MailDetail)new Mail2(s, i))];
                (_held, _types) = (6, Types2);
                break;
            case SAV2Stadium s:
                _mail = [.. Enumerable.Range(0, SAV2Stadium.MailboxHeldMailCount + SAV2Stadium.MailboxMailCount).Select(i => (MailDetail)new Mail2(s, i))];
                (_held, _types) = (SAV2Stadium.MailboxHeldMailCount, Types2);
                break;
            case SAV3 s:
                _mail = [.. Enumerable.Range(0, 16).Select(i => (MailDetail)s.LargeBlock.GetMail(i))];
                (_held, _types) = (6, Types3);
                break;
            case SAV4 s:
            {
                var box = Enumerable.Range(0, 20).Select(i => (MailDetail)s.GetMail(i)).ToList();
                (_blankVersion, _blankLanguage) = (((Mail4)box[^1]).AuthorVersion, ((Mail4)box[^1]).AuthorLanguage);
                _mail = [.. _party.Select(p => PartyLetter(((PK4)p).HeldMail, d => new Mail4(d))), .. box];
                (_held, _types) = (_party.Count, Types45);
                break;
            }
            case SAV5 s:
            {
                var box = Enumerable.Range(0, 20).Select(i => (MailDetail)s.GetMail(i)).ToList();
                (_blankVersion, _blankLanguage) = (((Mail5)box[^1]).AuthorVersion, ((Mail5)box[^1]).AuthorLanguage);
                _mail = [.. _party.Select(p => PartyLetter(((PK5)p).HeldMail, d => new Mail5(d))), .. box];
                (_held, _types) = (_party.Count, Types45);
                break;
            }
        }

        var entries = Enumerable.Range(0, _mail.Length).ToList();
        IReadOnlyList<int> Shown() => Context == EntityContext.Gen2 ? [.. entries.Where(i => i < _held || i - _held < BoxSize)] : entries;
        IReadOnlyList<int>? cache = null;
        int cachedSize = -1;
        IReadOnlyList<int> Items() { if (cache is null || cachedSize != BoxSize) (cache, cachedSize) = (Shown(), BoxSize); return cache; }

        var list = Lists.MasterDetail(F, Items, Label, Detail, 270, 640, null, Math.Min(_open, Math.Max(0, _mail.Length - 1)), i => _open = i);
        Control? size = Context != EntityContext.Gen2 ? null
            : F.Row("Letters in the PC", F.Num(() => BoxSize, v => SetBoxSize(v), 0, Stadium ? SAV2Stadium.MailboxMailCount : 10, 80), tip: "The game only shows this many letters from the mailbox");
        return Page(Ui.Section("Mail", Ui.Txt(Stadium ? "Letters stored in Stadium 2, as held letters and in the mailbox." : "Letters held by the Pokémon in your party, and letters kept in the PC.", "muted wrap"), size, list),
            Party(), Problems());
    }

    // Writing back

    private void Commit(int i)
    {
        var mail = _mail[i];
        switch (Sav)
        {
            case SAV2 s2:
                mail.CopyTo(s2);
                MirrorGen2(s2);
                break;
            // Party letters sit after the checksummed part of the Pokémon, so it stays valid.
            case SAV4 when i < _held:
                mail.CopyTo((PK4)_party[i]);
                Sav.SetPartySlotAtIndex(_party[i], i, EntityImportSettings.Verbatim);
                break;
            case SAV5 when i < _held:
                mail.CopyTo((PK5)_party[i]);
                Sav.SetPartySlotAtIndex(_party[i], i, EntityImportSettings.Verbatim);
                break;
            default:
                mail.CopyTo(Sav);
                break;
        }
    }

    /// <summary>Gold, Silver and Crystal keep a second copy of the party letters and the mailbox right after the first.</summary>
    private static void MirrorGen2(SAV2 s)
    {
        int size = Mail2.GetMailSize(s.Language);
        int ofs = 0x600, len = size * 6;
        s.Data.Slice(ofs, len).CopyTo(s.Data.Slice(ofs + len, len));
        ofs += len << 1;
        len = (size * 10) + 1;
        s.Data.Slice(ofs, len).CopyTo(s.Data.Slice(ofs + len, len));
    }

    private int BoxSizeOffset => Stadium ? Mail2.GetMailboxOffsetStadium2(Sav.Language) : Mail2.GetMailboxOffset(Sav.Language);
    private int BoxSize => Context != EntityContext.Gen2 ? 0 : Math.Min(Stadium ? SAV2Stadium.MailboxMailCount : 10, (int)Sav.Data[BoxSizeOffset]);

    private void SetBoxSize(int value)
    {
        Sav.Data[BoxSizeOffset] = (byte)value;
        if (Sav is SAV2 s2)
            MirrorGen2(s2);
    }

    private void Edit(int i, Action<MailDetail> change) { change(_mail[i]); Commit(i); }

    /// <summary>
    /// A party Pokémon's letter. Pokémon made outside the games carry zeros there, which would read as a Grass Mail
    /// with nothing written; that is shown as no letter (and only written back if you write one).
    /// </summary>
    private MailDetail PartyLetter(Span<byte> held, Func<byte[], MailDetail> make)
    {
        var mail = make(held.ToArray());
        if (!held.ContainsAnyExcept((byte)0))
            Blank(mail);
        return mail;
    }

    /// <summary>Empties a letter the way the game does.</summary>
    private void Blank(MailDetail m)
    {
        switch (m)
        {
            case Mail4 m4:
                // The engine's own blank leaves zeros, which the game reads as a Grass Mail; this matches the game's.
                m4.SetBlank(_blankLanguage, _blankVersion);
                m4.MailType = 0xFF;
                m4.AuthorName = string.Empty;
                for (int k = 0; k < 3; k++)
                    m4.SetAppearSpecies(k, ushort.MaxValue);
                for (int y = 0; y < 3; y++)
                {
                    for (int x = 0; x < 4; x++)
                        m4.SetMessage(y, x, x == 1 ? (ushort)0 : ushort.MaxValue);
                }
                break;
            case Mail5 m5:
                m5.SetBlank(_blankLanguage, _blankVersion);
                break;
            default:
                m.SetBlank();
                break;
        }
    }

    // Pieces

    private string Where(int i) => i < _held ? (Stadium ? $"Held letter {i + 1}" : $"Party {i + 1}") : $"Mailbox {i - _held + 1}";

    private string Summary(int i)
    {
        var m = _mail[i];
        return m.IsEmpty switch
        {
            true => "Empty",
            null => "Damaged letter",
            _ => m.AuthorName is { Length: > 0 } a ? $"From {a}" : "From someone",
        };
    }

    private int ItemOf(MailDetail m) => Context <= EntityContext.Gen3 ? m.MailType : m.IsEmpty == false ? _types[m.MailType] : 0;

    private int NationalItem(int item) => Context switch
    {
        EntityContext.Gen2 => item is > 0 and <= byte.MaxValue ? ItemConverter.GetItemFuture2((byte)item) : 0,
        EntityContext.Gen3 => ItemConverter.GetItemFuture3((ushort)item),
        _ => item,
    };

    private string ItemName(int item)
    {
        var names = GameInfo.Strings.GetItemStrings(Context, Sav.Version);
        return item > 0 && item < names.Length ? names[item] : "None";
    }

    private Control Label(Form f, int i) => Ui.Row("Auto,*", 8,
        f.Pic(() => Sprite.Item(NationalItem(ItemOf(_mail[i])), EntityContext.Gen4), 24, 24),
        Ui.V(0, Ui.Txt(Where(i), "faint caption"), f.Label(() => Summary(i)).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)));

    private IReadOnlyList<ComboItem> TypeItems()
    {
        // Gen 2 and 3 store the item number; Gen 4 and 5 store the position in the list, and 255 for none.
        var none = new ComboItem("None (no letter)", Context <= EntityContext.Gen3 ? 0 : 0xFF);
        return [none, .. _types.Select((t, n) => new ComboItem(ItemName(t), Context <= EntityContext.Gen3 ? t : n))];
    }

    private Control Detail(Form f, int i)
    {
        MailDetail M() => _mail[i];
        var languages = GameInfo.LanguageDataSource(Sav.Generation, Context);
        var types = TypeItems();
        var type = f.Pick(types, () => types.Any(t => t.Value == M().MailType) ? M().MailType : -1, v => Edit(i, m => { bool was = m.IsEmpty == true; if (was) Blank(m); m.MailType = v; if (was && m.IsEmpty == false) FromPlayer(m); }), v => Sprite.Item(NationalItem(Context <= EntityContext.Gen3 ? v : v is >= 0 and < 12 ? _types[v] : 0), EntityContext.Gen4));
        var author = Ui.Section("Written by",
            f.Row("Name", f.Text(() => M().AuthorName, v => Edit(i, m => m.AuthorName = v), Context == EntityContext.Gen2 && Sav.Language == (int)LanguageID.Japanese ? 5 : Context == EntityContext.Gen2 && Sav.Language == (int)LanguageID.Korean ? 10 : 7, 200)),
            f.Row("Trainer ID", f.Num(() => M().AuthorTID, v => Edit(i, m => m.AuthorTID = (ushort)v), 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            Context == EntityContext.Gen2 ? null : f.Row("Secret ID", f.Num(() => M().AuthorSID, v => Edit(i, m => m.AuthorSID = (ushort)v), 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            Context < EntityContext.Gen4 ? null : f.Row("Gender", Views.Entity.MainTab.GenderPicker(f, () => (byte)(M().AuthorGender & 1), v => Edit(i, m => m.AuthorGender = (byte)((m.AuthorGender & 0xFE) | (v & 1))))),
            f.EnabledWhen(f.Row("Language", f.Pick(languages, () => M().AuthorLanguage, v => Edit(i, m => m.AuthorLanguage = (byte)v), width: 200)), () => Context != EntityContext.Gen2 || !(Sav is SAV2 { Japanese: true } or SAV2 { Korean: true })),
            Context < EntityContext.Gen4 ? null : f.Row("Game", f.Pick(GameInfo.Sources.VersionDataSource.Where(v => ((GameVersion)v.Value).Context == Context).ToList(), () => M().AuthorVersion, v => Edit(i, m => m.AuthorVersion = (byte)v), width: 200)));
        var written = f.When(Ui.V(14, author, Message(f, i), Appear(f, i)), () => M().IsEmpty != true);
        return Ui.V(14,
            Ui.SectionWith(Where(i), f.When(Ui.Btn("Delete letter", () => Delete(f, i).Forget(), "trash-2", "small danger").Id("mail-delete"), () => M().IsEmpty != true),
                f.Row("Letter", type.Id("mail-type")),
                f.When(Ui.Txt("No letter here. Choose a kind of letter to write one; it starts out signed with your name.", "muted wrap"), () => M().IsEmpty == true),
                f.When(Ui.Txt("This letter has a type the game doesn't know. Choose a type, or delete it.", "warn wrap"), () => M().IsEmpty is null)),
            written);
    }

    /// <summary>A new letter is signed by the player, the way the game writes one.</summary>
    private void FromPlayer(MailDetail m)
    {
        // Generated saves can hold spaces where a blank letter has none.
        if (!string.IsNullOrWhiteSpace(m.AuthorName))
            return;
        m.AuthorTID = Sav.TID16;
        if (Context != EntityContext.Gen2)
            m.AuthorSID = Sav.SID16;
        if (Context >= EntityContext.Gen4)
        {
            m.AuthorGender = (byte)((m.AuthorGender & 0xFE) | (Sav.Gender & 1));
            m.AuthorVersion = (byte)Sav.Version;
        }
        if (Context != EntityContext.Gen2 || Sav is SAV2 { Japanese: false, Korean: false })
            m.AuthorLanguage = (byte)Sav.Language;
        m.AuthorName = Sav.OT;
    }

    private Control Message(Form f, int i)
    {
        MailDetail M() => _mail[i];
        if (Context == EntityContext.Gen2)
        {
            int width = Sav is SAV2 { Korean: true } ? 32 : 16;
            bool user = M().UserEntered;
            void Set(string? one, string? two, bool? typed)
                => Edit(i, m => m.SetMessage(one ?? m.GetMessage(false), two ?? m.GetMessage(true), typed ?? m.UserEntered));
            return Ui.Section("Message",
                f.Row("First line", f.Text(() => M().GetMessage(false), v => Set(v, null, null), width)),
                f.Row("Second line", f.Text(() => M().GetMessage(true), v => Set(null, v, null), width)),
                f.Row("Typed by a player", f.Toggle(null, () => M().UserEntered, v => Set(null, null, v)), tip: "Letters written in the game are typed by a player; letters from events are not"));
        }
        int words = Context == EntityContext.Gen3 ? 3 : 4;
        var grid = Ui.G(string.Join(',', Enumerable.Repeat("*", words)), "Auto,Auto,Auto");
        grid.ColumnSpacing = 8; grid.RowSpacing = 8;
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < words; x++)
            {
                int row = y, col = x;
                grid.Children.Add(f.Num(() => M().GetMessage(row, col), v => Edit(i, m => m.SetMessage(row, col, (ushort)v)), 0, ushort.MaxValue).Named($"Line {row + 1} word {col + 1}").At(row, col));
            }
        }
        return Ui.Section("Message", Ui.Txt("Each line is made of easy-chat words, stored as numbers", "muted wrap"), grid,
            M() is Mail5 ? f.Row("Ending", f.Num(() => ((Mail5)M()).MessageEnding, v => Edit(i, m => ((Mail5)m).MessageEnding = (ushort)v), 0, ushort.MaxValue, 100)) : null);
    }

    private Control? Appear(Form f, int i)
    {
        MailDetail M() => _mail[i];
        switch (Context)
        {
            case EntityContext.Gen2:
                return Ui.Section("Picture", f.Row("Pokémon", Parts.Species(f, () => M().AppearPKM, v => Edit(i, m => m.AppearPKM = (ushort)v), EntityContext.Gen2)));
            case EntityContext.Gen3:
            {
                var items = new List<ComboItem>();
                foreach (var s in GameInfo.FilteredSources.Species)
                {
                    var national = (ushort)s.Value;
                    if (national != (ushort)Species.Unown)
                    {
                        items.Add(new ComboItem(s.Text, SpeciesConverter.GetInternal3(national)));
                        continue;
                    }
                    for (int n = 0; n < 26; n++) items.Add(new ComboItem($"{s.Text} ({(char)('A' + n)})", 30000 + n));
                    items.Add(new ComboItem($"{s.Text} (!)", 30026));
                    items.Add(new ComboItem($"{s.Text} (?)", 30027));
                }
                IImage? Icon(int v) => v >= 30000 ? SpriteArt.Of((ushort)Species.Unown, (byte)(v - 30000), context: EntityContext.Gen3, scale: 2)?.Image
                    : SpeciesConverter.GetNational3((ushort)v) is var n and > 0 ? SpriteArt.Of(n, context: EntityContext.Gen3, scale: 2)?.Image : null;
                return Ui.Section("Picture", f.Row("Pokémon", f.Pick(items, () => M().AppearPKM, v => Edit(i, m => m.AppearPKM = (ushort)v), Icon, true)));
            }
            case EntityContext.Gen4 when M() is Mail4:
            {
                Mail4 Four() => (Mail4)_mail[i];
                var species = GameInfo.FilteredSources.Species.Where(s => s.Value > 0).Prepend(new ComboItem("None", 0)).ToList();
                return Ui.Section("Pictures", Enumerable.Range(0, 3).Select(n => f.Row($"Pokémon {n + 1}", Parts.Species(f,
                    () => Four().GetAppearSpecies(n) is var v && v is >= 7 and < 0xFFFF ? v - 7 : 0,
                    v => Edit(i, m => ((Mail4)m).SetAppearSpecies(n, (ushort)(v == 0 ? 0 : v + 7))), EntityContext.Gen4, items: species))));
            }
            case EntityContext.Gen5 when M() is Mail5:
                return Ui.Section("Extra values", Enumerable.Range(0, 3).Select(n => f.Row($"Value {n + 1}", f.Num(() => ((Mail5)_mail[i]).GetMisc(n), v => Edit(i, m => ((Mail5)m).SetMisc(n, v)), 0, ushort.MaxValue, 100))));
        }
        return null;
    }

    private async Task Delete(Form f, int i)
    {
        bool clearItem = false;
        bool held = Context == EntityContext.Gen3
            ? i < 6 && _party.OfType<PK3>().Any(p => p.HeldMailID == i && IsMail(p.HeldItem))
            : i < _held && i < _party.Count && IsMail(_party[i].HeldItem);
        if (held)
        {
            var choice = await Dialogs.Ask("Delete this letter?", "A Pokémon in your party is holding it. Take the letter away from the Pokémon too?", ["Delete and take it away", "Only delete the letter", "Cancel"]);
            if (choice is 2 or < 0)
                return;
            clearItem = choice == 0;
        }
        f.Set(() =>
        {
            Blank(_mail[i]);
            Commit(i);
            if (!clearItem)
                return;
            for (int p = 0; p < _party.Count; p++)
            {
                var pk = _party[p];
                bool holds = Context == EntityContext.Gen3 ? ((PK3)pk).HeldMailID == i : p == i;
                if (!holds || !IsMail(pk.HeldItem))
                    continue;
                pk.HeldItem = 0;
                if (pk is PK3 pk3) pk3.HeldMailID = -1;
                // The held item is covered by the checksum; without a new one the game shows a Bad Egg.
                pk.RefreshChecksum();
                Sav.SetPartySlotAtIndex(pk, p, EntityImportSettings.Verbatim);
            }
        });
        Dialogs.Toast("Deleted the letter", "trash-2");
    }

    private bool IsMail(int item) => _types.Contains(item);

    /// <summary>Which party Pokémon hold letters. In Ruby, Sapphire and Emerald a Pokémon points at one of the six letters by number.</summary>
    private Control? Party()
    {
        if (Stadium || _party.Count == 0)
            return null;
        var rows = Enumerable.Range(0, _party.Count).ToList();
        return Ui.Section("Party", Ui.Txt(Context == EntityContext.Gen3 ? "Each Pokémon holding a letter points at one of the six party letters." : "A Pokémon holding a letter keeps it in the letter slot with the same number.", "muted wrap"),
            Lists.Table<int>(F, () => rows, double.NaN,
                new("Pokémon", "*", (_, p) => Parts.Mon(_party[p].Species, _party[p].Form, _party[p].IsShiny, Context, _party[p].Nickname)),
                new("Holding", "200", (rf, p) => rf.Label(() => IsMail(_party[p].HeldItem) ? ItemName(_party[p].HeldItem) : "No letter", "muted")),
                new("Letter", "110", (rf, p) => Context != EntityContext.Gen3 ? Ui.Txt($"{p + 1}", "faint num")
                    : rf.Pick([new ComboItem("None", -1), .. Enumerable.Range(0, 6).Select(n => new ComboItem($"Letter {n + 1}", n))],
                        () => ((PK3)_party[p]).HeldMailID is var id && id is >= -1 and <= 5 ? id : -1,
                        v => { ((PK3)_party[p]).HeldMailID = (sbyte)v; Sav.SetPartySlotAtIndex(_party[p], p, EntityImportSettings.Verbatim); }))));
    }

    /// <summary>The same checks PKHeX makes before saving, shown while you edit.</summary>
    private Control Problems()
    {
        List<string> Check()
        {
            var list = new List<string>();
            if (Context == EntityContext.Gen3)
            {
                var ids = _party.Select(p => (int)((PK3)p).HeldMailID).ToList();
                for (int p = 0; p < _party.Count; p++)
                {
                    int h = ids[p];
                    var name = $"{_party[p].Nickname} (party {p + 1})";
                    if (IsMail(_party[p].HeldItem))
                    {
                        if (h is < 0 or > 5) list.Add($"{name} holds a letter but doesn't point at one.");
                        else if (_mail[h].IsEmpty == true) list.Add($"{name} points at letter {h + 1}, which is empty.");
                    }
                    else if (h != -1)
                    {
                        list.Add($"{name} holds no letter but points at letter {h + 1}.");
                    }
                }
                for (int n = 0; n < 6; n++)
                {
                    int count = ids.Count(x => x == n);
                    if (count > 1) list.Add($"Letter {n + 1} is claimed by {count} Pokémon.");
                    if (_mail[n].IsEmpty == false && count == 0) list.Add($"Letter {n + 1} isn't held by any Pokémon.");
                }
            }
            else if (!Stadium)
            {
                for (int p = 0; p < _party.Count && p < _mail.Length; p++)
                {
                    bool holds = IsMail(_party[p].HeldItem);
                    if (holds && _mail[p].IsEmpty == true) list.Add($"{_party[p].Nickname} (party {p + 1}) holds a letter, but its letter slot is empty.");
                    else if (!holds && _mail[p].IsEmpty == false && Context != EntityContext.Gen5) list.Add($"Party letter {p + 1} has a letter, but {_party[p].Nickname} doesn't hold one.");
                }
            }
            for (int n = 0; n < _mail.Length; n++)
            {
                if (_mail[n].IsEmpty is null)
                    list.Add($"{Where(n)} has a type the game doesn't know.");
            }
            return list;
        }
        var text = F.Label(() => string.Join('\n', Check()), "warn wrap");
        return F.When(Ui.Section("Things the game may not accept", text), () => Check().Count > 0);
    }
}
