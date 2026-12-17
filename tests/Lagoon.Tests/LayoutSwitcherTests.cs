using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class LayoutSwitcherTests
{
    // typed in the English layout, meant Russian
    [Theory]
    [InlineData("ghbdtn", "привет")]
    [InlineData("cgfcb,j", "спасибо")]
    [InlineData("gj;fkeqcnf", "пожалуйста")]
    [InlineData("rybuf", "книга")]       // not in the word list: the plausibility check catches it
    [InlineData("cnjk", "стол")]
    [InlineData("jryj", "окно")]
    [InlineData("gecnm", "пусть")]
    [InlineData("xt", "че")]             // morstq's live examples: short words,
    [InlineData("nfv", "там")]           // words with ; (ж) inside, and пусть
    [InlineData("nj;t", "тоже")]
    [InlineData("ofc", "щас")]
    [InlineData(",ele", "буду")]         // frequent forms the dictionary lacks
    [InlineData("vjuen", "могут")]
    [InlineData("vt;le", "между")]
    [InlineData("ns", "ты")]             // two-letter words convert too
    [InlineData("rfr", "как")]
    [InlineData("xnj", "что")]
    // dictionary words: the typed form looks plausible, only the built-in
    // Russian dictionary (~899k forms) knows the other reading is real
    [InlineData(",b,kbjntrf", "библиотека")]
    [InlineData("rkfdbfnehf", "клавиатура")]
    [InlineData("vjybnjh", "монитор")]
    [InlineData("fcnhjyjvbz", "астрономия")]
    [InlineData("[jkjlbkmybr", "холодильник")]
    // strong language and slang: the dictionaries do not carry them, and the
    // typed forms contain layout punctuation ([ , . ;) that used to score 0
    [InlineData(",kz", "бля")]
    [InlineData("yf[eq", "нахуй")]
    [InlineData("gj[eq", "похуй")]
    [InlineData("[eqyz", "хуйня")]
    [InlineData("gbpltw", "пиздец")]
    [InlineData("t,fnm", "ебать")]
    [InlineData("cerf", "сука")]
    [InlineData("velfr", "мудак")]
    [InlineData("pft,bcm", "заебись")]
    [InlineData("j[etyyj", "охуенно")]
    // everyday forms missing from the dictionary bases
    [InlineData("xj", "чо")]
    [InlineData("dfot", "ваще")]
    [InlineData("rfgtw", "капец")]
    [InlineData("nfrbt", "такие")]
    [InlineData("cnfhfz", "старая")]
    [InlineData("[jxtim", "хочешь")]
    // unknown word with layout punctuation inside: the punctuation penalty
    // alone (no dictionary, no mapped list) now catches it
    [InlineData("lj[jlbim", "доходишь")]
    // the exception class above must not block the reverse direction:
    // typed in the wrong layout these still convert
    [InlineData("gjxtve", "почему")]
    [InlineData("rbr", "кик")]
    [InlineData("rfrfz", "какая")]
    [InlineData(",eltn", "будет")]
    [InlineData("xbn", "чит")]
    [InlineData("rfnrf", "катка")]
    // internet-slang sweep: the reverse direction still converts
    [InlineData("jrt", "оке")]
    [InlineData("jrtq", "окей")]
    [InlineData("kflyj", "ладно")]
    [InlineData("gjyznyj", "понятно")]
    [InlineData("rjytxyj", "конечно")]
    [InlineData("ghbd", "прив")]
    [InlineData("cgfcb,", "спасиб")]
    [InlineData("[f[f", "хаха")]
    [InlineData("kfqr", "лайк")]
    [InlineData("cnhbv", "стрим")]
    [InlineData("crhby", "скрин")]
    public void RussianTypedInEnglishIsFixed(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    // typed in the Russian layout, meant English
    [Theory]
    [InlineData("руддщ", "hello")]
    [InlineData("еру", "the")]
    [InlineData("ерфтлы", "thanks")]
    [InlineData("сщьзгеук", "computer")]
    [InlineData("пп", "gg")]
    // dictionary words from the built-in English list (~88k with affix forms)
    [InlineData("цштвщцы", "windows")]
    [InlineData("лунищфкв", "keyboard")]
    [InlineData("вшсешщтфкн", "dictionary")]
    [InlineData("фыекщтщьн", "astronomy")]
    [InlineData("ше", "it")]             // two letters, known only via the dictionary
    [InlineData("агсл", "fuck")]         // strong language converts both ways
    [InlineData("ыер", "shit")]
    [InlineData("ишеср", "bitch")]
    [InlineData("зщп", "pog")]
    [InlineData("ыгы", "sus")]
    public void EnglishTypedInRussianIsFixed(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: false));

    // correct text is left alone
    [Theory]
    [InlineData("hello", "руддщ", true)]
    [InlineData("привет", "ghbdtn", false)]
    [InlineData("privet", "зкшмуе", true)]    // transliteration is not a layout mistake
    [InlineData("spasibo", "ызфышищ", true)]
    [InlineData("wasd", "цфыв", true)]        // game keys
    [InlineData("try", "екн", true)]
    [InlineData("fly", "адн", true)]
    [InlineData("rhythm", "крнерь", true)]
    [InlineData("туче", "next", false)]       // a real Russian word, not "next" mistyped
    [InlineData("работа", "hf,jnf", false)]
    [InlineData("work", "цщкл", true)]
    [InlineData("acne", "фсту", true)]    // rare letter pair, but a real English word
    [InlineData("vs", "мы", true)]        // versus stays versus
    [InlineData("gg", "пп", true)]        // typed in English, stays English
    [InlineData("her", "рук", true)]      // both readings are real words: typed one wins
    [InlineData("bob", "ищи", true)]
    [InlineData("рук", "her", false)]
    // "руку" reported 2026-12-15: inflected forms missing from the Russian
    // dictionary whose readings are English words really converted
    // ("руку" -> "here", "руки" -> "herb"); the paradigm stays Russian and
    // the reverse readings stay English
    [InlineData("рука", "herf", false)]
    [InlineData("руку", "here", false)]
    [InlineData("ручка", "hexrf", false)]
    [InlineData("руки", "herb", false)]
    [InlineData("руке", "hert", false)]
    [InlineData("рукой", "herjq", false)]
    [InlineData("рукам", "herfv", false)]
    [InlineData("руками", "herfvb", false)]
    [InlineData("руках", "herf[", false)]
    [InlineData("ручку", "hexre", false)]
    [InlineData("ручки", "hexrb", false)]
    [InlineData("here", "руку", true)]
    [InlineData("herb", "руки", true)]
    [InlineData("ок", "jr", false)]       // slang, not "jr" mistyped
    [InlineData("ща", "of", false)]
    [InlineData("мда", "vlf", false)]
    [InlineData("dj", "во", true)]        // DJ stays DJ
    [InlineData("lol", "дщд", true)]
    [InlineData("keyboard", "лунищфкв", true)]
    [InlineData("библиотека", ",b,kbjntrf", false)]
    [InlineData("don't", "вщтэе", true)]   // apostrophe is not a layout mistake
    [InlineData("o'clock", "щэсдщсл", true)]
    [InlineData("can't", "сфтэе", true)]
    public void CorrectTextIsLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // abbreviations and slang written as-is: the other-layout reading is a
    // dictionary word ("пк" -> "gr", "тг" -> "nu", "вк" -> "dr") or the typed
    // form looks like gibberish ("впн", "pls"), but they must stay untouched
    [Theory]
    [InlineData("пк", "gr", false)]
    [InlineData("тг", "nu", false)]
    [InlineData("тгк", "nur", false)]
    [InlineData("нфт", "nat", false)]
    [InlineData("ещё", "tot", false)]
    [InlineData("вк", "dr", false)]
    [InlineData("гг", "uu", false)]
    [InlineData("лол", "kjk", false)]
    [InlineData("кек", "rtr", false)]
    [InlineData("имхо", "bv[j", false)]
    [InlineData("дс", "lc", false)]
    [InlineData("впн", "dgy", false)]
    [InlineData("ии", "bb", false)]
    [InlineData("афк", "far", false)]
    [InlineData("vk", "мл", true)]
    [InlineData("pc", "зс", true)]
    [InlineData("tg", "еп", true)]
    [InlineData("pls", "зды", true)]
    [InlineData("wtf", "цеа", true)]
    [InlineData("afk", "фал", true)]
    [InlineData("dns", "вты", true)]
    [InlineData("ctrl", "секд", true)]   // key names stay as written
    [InlineData("секд", "ctrl", false)]
    [InlineData("сеак", "ctfr", false)]
    [InlineData("alt", "фде", true)]
    [InlineData("shift", "ыршае", true)]
    [InlineData("esc", "уыс", true)]
    [InlineData("tab", "ефи", true)]
    [InlineData("del", "вуз", true)]
    [InlineData("enter", "утеук", true)]
    [InlineData("win", "цшт", true)]
    // short function words and gaming slang (reported: "почему", "кик");
    // forms the dictionary bases do not carry, swept as a class
    [InlineData("почему", "gjxtve", false)]
    [InlineData("какая", "rfrfz", false)]
    [InlineData("такие", "nfrbt", false)]
    [InlineData("нужно", "ye;yj", false)]
    [InlineData("должен", "ljk;ty", false)]
    [InlineData("будет", ",eltn", false)]
    [InlineData("была", ",skf", false)]
    [InlineData("кик", "rbr", false)]
    [InlineData("бан", ",fy", false)]
    [InlineData("мут", "ven", false)]
    [InlineData("чит", "xbn", false)]
    [InlineData("скилл", "crbkk", false)]
    [InlineData("катка", "rfnrf", false)]
    [InlineData("лут", "ken", false)]      // really converted before: "ken" is a dictionary word
    [InlineData("дд", "ll", false)]        // same: "ll" is in the English dictionary
    [InlineData("вп", "dg", false)]
    [InlineData("ульт", "ekmn", false)]
    [InlineData("ульта", "ekmnf", false)]
    [InlineData("вип", "dbg", false)]
    [InlineData("lvl", "дмд", true)]
    [InlineData("gank", "пфтл", true)]
    [InlineData("ult", "где", true)]       // gaming term wins over "где" mistyped
    // internet/chat slang sweep (reported: "ок", "оке"; ~1500 forms checked
    // against the dictionaries, 364 added). Sample by category; several
    // really false-converted before: "кк" -> "rr", "сек" -> "ctr",
    // "brb", "gtg", "fml", "tldr", "frfr", "дз", "зп", "рпг", "лс", "мгм"
    [InlineData("оке", "jrt", false)]
    [InlineData("окей", "jrtq", false)]
    [InlineData("кк", "rr", false)]
    [InlineData("мгм", "vuv", false)]
    [InlineData("ладно", "kflyj", false)]
    [InlineData("поняла", "gjyzkf", false)]
    [InlineData("ясно", "zcyj", false)]
    [InlineData("понятно", "gjyznyj", false)]
    [InlineData("конечно", "rjytxyj", false)]
    [InlineData("прикольно", "ghbrjkmyj", false)]
    [InlineData("ништяк", "ybinzr", false)]
    [InlineData("прив", "ghbd", false)]
    [InlineData("здрасте", "plhfcnt", false)]
    [InlineData("споки", "cgjrb", false)]
    [InlineData("покапока", "gjrfgjrf", false)]
    [InlineData("спасиб", "cgfcb,", false)]
    [InlineData("пасиб", "gfcb,", false)]
    [InlineData("извини", "bpdbyb", false)]
    [InlineData("прости", "ghjcnb", false)]
    [InlineData("нзч", "ypx", false)]
    [InlineData("хаха", "[f[f", false)]
    [InlineData("хехе", "[t[t", false)]
    [InlineData("гы", "us", false)]
    [InlineData("ппц", "ggw", false)]
    [InlineData("капец", "rfgtw", false)]
    [InlineData("кста", "rcnf", false)]
    [InlineData("щас", "ofc", false)]
    [InlineData("сек", "ctr", false)]
    [InlineData("инет", "bytn", false)]
    [InlineData("акк", "frr", false)]
    [InlineData("лайк", "kfqr", false)]
    [InlineData("репост", "htgjcn", false)]
    [InlineData("сторис", "cnjhbc", false)]
    [InlineData("видос", "dbljc", false)]
    [InlineData("мемчик", "vtvxbr", false)]
    [InlineData("стрим", "cnhbv", false)]
    [InlineData("личка", "kbxrf", false)]
    [InlineData("лс", "kc", false)]
    [InlineData("скрин", "crhby", false)]
    [InlineData("тиммейт", "nbvvtqn", false)]
    [InlineData("лутать", "kenfnm", false)]
    [InlineData("ливнуть", "kbdyenm", false)]
    [InlineData("апнуть", "fgyenm", false)]
    [InlineData("буст", ",ecn", false)]
    [InlineData("гайд", "ufql", false)]
    [InlineData("билд", ",bkl", false)]
    [InlineData("абилка", "f,bkrf", false)]
    [InlineData("ачивка", "fxbdrf", false)]
    [InlineData("квест", "rdtcn", false)]
    [InlineData("данж", "lfy;", false)]
    [InlineData("моб", "vj,", false)]
    [InlineData("нпс", "ygc", false)]
    [InlineData("пвп", "gdg", false)]
    [InlineData("рпг", "hgu", false)]
    [InlineData("универ", "eybdth", false)]
    [InlineData("домашка", "ljvfirf", false)]
    [InlineData("дз", "lp", false)]
    [InlineData("препод", "ghtgjl", false)]
    [InlineData("созвон", "cjpdjy", false)]
    [InlineData("зп", "pg", false)]
    [InlineData("выхи", "ds[b", false)]
    [InlineData("умничка", "evybxrf", false)]
    [InlineData("лузер", "kepth", false)]
    [InlineData("часто", "xfcnj", false)]
    [InlineData("редко", "htlrj", false)]
    [InlineData("обычно", "j,sxyj", false)]
    [InlineData("возможно", "djpvj;yj", false)]
    [InlineData("может", "vj;tn", false)]
    [InlineData("классно", "rkfccyj", false)]
    [InlineData("okey", "щлун", true)]
    [InlineData("sus", "ыгы", true)]
    [InlineData("nocap", "тщсфз", true)]
    [InlineData("frfr", "акак", true)]
    [InlineData("ngl", "тпд", true)]
    [InlineData("pog", "зщп", true)]
    [InlineData("brb", "ики", true)]
    [InlineData("gtg", "пеп", true)]
    [InlineData("ttyl", "еенд", true)]
    [InlineData("ikr", "шлк", true)]
    [InlineData("idc", "швс", true)]
    [InlineData("fml", "аьд", true)]
    [InlineData("smh", "ыьр", true)]
    [InlineData("wyd", "цнв", true)]
    [InlineData("lmk", "дьл", true)]
    [InlineData("hmu", "рьг", true)]
    [InlineData("tysm", "еныь", true)]
    [InlineData("omw", "щьц", true)]
    [InlineData("irl", "шкд", true)]
    [InlineData("tldr", "едвк", true)]
    [InlineData("cya", "снф", true)]
    [InlineData("gn", "пт", true)]
    [InlineData("gl", "пд", true)]
    [InlineData("xd", "чв", true)]
    [InlineData("haha", "рфрф", true)]
    [InlineData("bruh", "икгр", true)]
    [InlineData("acc", "фсс", true)]
    [InlineData("repost", "кузщые", true)]
    [InlineData("dms", "вьы", true)]
    [InlineData("debuff", "вуигаа", true)]
    [InlineData("strat", "ыекфе", true)]
    [InlineData("headshot", "руфвырще", true)]
    [InlineData("cooldown", "сщщдвщцт", true)]
    [InlineData("respawn", "куызфцт", true)]
    [InlineData("npc", "тзс", true)]
    [InlineData("pvp", "змз", true)]
    [InlineData("rpg", "кзп", true)]
    [InlineData("bestie", "иуыешу", true)]
    [InlineData("fam", "афь", true)]
    [InlineData("yall", "нфдд", true)]
    public void AbbreviationsAreLeftAlone(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    // ...but "ds"/"yt" typed in English are "вы"/"не" in the wrong layout far
    // more often than Discord/YouTube, so those conversions still win
    [Theory]
    [InlineData("ds", "вы")]
    [InlineData("yt", "не")]
    [InlineData("tt", "ее")]
    public void CommonRussianWordsStillConvertFromEnglish(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    [Fact]
    public void UserExceptionWordsAreLeftAloneInBothLayouts()
    {
        try
        {
            // stored messy on purpose: normalisation trims, lower-cases, dedupes
            LayoutSwitcher.SetUserNeverConvert(new[] { "  DS ", "ds", "", "руддщ" });
            Assert.False(LayoutSwitcher.ShouldConvert("ds", "вы", typedEnglish: true));
            Assert.False(LayoutSwitcher.ShouldConvert("руддщ", "hello", typedEnglish: false));
            // ordinary conversion around the exceptions is untouched
            Assert.True(LayoutSwitcher.ShouldConvert("ghbdtn", "привет", typedEnglish: true));
        }
        finally
        {
            LayoutSwitcher.SetUserNeverConvert(Array.Empty<string>());
        }
        // and with the list cleared the same words convert again
        Assert.True(LayoutSwitcher.ShouldConvert("ds", "вы", typedEnglish: true));
    }

    [Fact]
    public void ExceptionWordNormalisation() =>
        Assert.Equal("пк", LayoutSwitcher.NormalizeNeverConvertWord("  ПК "));

    [Fact]
    public void BuiltInExceptionsCoverAbbreviations() =>
        Assert.True(LayoutSwitcher.BuiltInNeverConvertCount > 50,
            $"only {LayoutSwitcher.BuiltInNeverConvertCount} built-in exceptions");

    // everyday inflected forms added 2026-12-12: the dictionary bases do not
    // carry them, the typed forms are not English words
    [Theory]
    [InlineData("yfgbie", "напишу")]
    [InlineData("gjpdjyb", "позвони")]
    [InlineData(";le", "жду")]
    [InlineData("gjqle", "пойду")]
    [InlineData("ghbt[fk", "приехал")]
    [InlineData("vj;tim", "можешь")]
    [InlineData("gjyzk", "понял")]
    [InlineData("db;e", "вижу")]
    [InlineData("k.,k.", "люблю")]
    [InlineData("cltkf.", "сделаю")]
    [InlineData("hf,jnf.", "работаю")]
    [InlineData("cgk.", "сплю")]
    [InlineData("crfpfk", "сказал")]
    [InlineData("gjvjukf", "помогла")]
    [InlineData("regbk", "купил")]
    [InlineData("jnghfdbk", "отправил")]
    [InlineData("pf,sk", "забыл")]
    [InlineData("yflt.cm", "надеюсь")]
    [InlineData(",j.cm", "боюсь")]
    [InlineData("execm", "учусь")]
    [InlineData("ye;ty", "нужен")]
    [InlineData("ljvf", "дома")]
    [InlineData("rf;lst", "каждые")]
    [InlineData("vfibys", "машины")]
    [InlineData("ntktajys", "телефоны")]
    [InlineData("gjplhfdktybz", "поздравления")]
    [InlineData("rhby;", "кринж")]
    [InlineData("dfq,", "вайб")]
    [InlineData("gjujlb", "погоди")]
    [InlineData("ukzym", "глянь")]
    public void NewEverydayRussianFormsConvert(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: true));

    // contractions and slang typed in the Russian layout
    [Theory]
    [InlineData("вщте", "dont")]
    [InlineData("шыте", "isnt")]
    [InlineData("сщгдвте", "couldnt")]
    [InlineData("нщгку", "youre")]
    [InlineData("ерунку", "theyre")]
    [InlineData("шму", "ive")]
    [InlineData("нщгдд", "youll")]
    [InlineData("фште", "aint")]
    [InlineData("црфесрф", "whatcha")]
    [InlineData("зкщддн", "prolly")]
    [InlineData("дьфщ", "lmao")]
    [InlineData("здя", "plz")]
    [InlineData("тщщиы", "noobs")]
    [InlineData("ппцз", "ggwp")]
    public void NewEnglishContractionsConvert(string typed, string candidate) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish: false));

    // code, acronyms, names and laughter must not be "fixed" by accident
    [Theory]
    [InlineData("win11", "цшт11", true)]
    [InlineData("mp3", "ьз3", true)]
    [InlineData("aaa", "ффф", true)]
    [InlineData("ххх", "xxx", false)]
    [InlineData("спб", "cg,", false)]
    [InlineData("мск", "vcr", false)]
    [InlineData("рф", "ha", false)]
    [InlineData("сша", "cif", false)]
    [InlineData("ук", "er", false)]
    [InlineData("json", "ощыщт", true)]
    [InlineData("html", "реьд", true)]
    [InlineData("https", "реезы", true)]
    [InlineData("api", "фзш", true)]
    public void CodeAndAbbreviationsStay(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    [Theory]
    [InlineData("camelCase", "сфьудСфыу", true)]
    [InlineData("iPhone", "шЗрщту", true)]
    [InlineData("YouTube", "НщгЕгиу", true)]
    [InlineData("McDonald", "ЬсВщтфдв", true)]
    [InlineData("NASA", "ТФЫФ", true)]       // acronym: plausibility alone never converts caps
    [InlineData("JSON", "ОЩЫЩТ", true)]
    public void MixedCaseAndAcronymsStay(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvertTyped(typed, candidate, typedEnglish));

    [Theory]
    [InlineData("GHBDTN", "привет", true)]   // caps, but the other reading is a real word
    [InlineData("Ghbdtn", "привет", true)]   // capitalised at a sentence start
    [InlineData("РУДДЩ", "hello", false)]
    public void CapsWordsWithKnownReadingConvert(string typed, string candidate, bool typedEnglish) =>
        Assert.True(LayoutSwitcher.ShouldConvertTyped(typed, candidate, typedEnglish));

    [Theory]
    [InlineData('@', true)] [InlineData('/', true)] [InlineData('\\', true)]
    [InlineData('_', true)] [InlineData('=', true)] [InlineData('#', true)]
    [InlineData('1', true)] [InlineData('9', true)]
    [InlineData('.', false)] [InlineData(',', false)] [InlineData('!', false)]
    [InlineData('?', false)] [InlineData(':', false)] [InlineData(';', false)]
    [InlineData('\0', false)]
    public void CodeBoundariesAreRecognised(char boundary, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.IsCodeBoundary(boundary));

    // CapsLock logic: Shift cancels CapsLock on letters, CapsLock never
    // affects layout-punctuation keys, and case is preserved per letter
    [Theory]
    [InlineData('A', false, false, false)]
    [InlineData('A', true, false, true)]
    [InlineData('A', false, true, true)]
    [InlineData('A', true, true, false)]    // Shift+CapsLock types lower case
    [InlineData(0xDB, false, true, false)]  // [ is х: CapsLock does not raise it
    [InlineData(0xDB, true, false, true)]
    [InlineData(0xBC, false, true, false)]  // , is б
    [InlineData(0xBA, true, true, true)]    // ; is ж, Shift raises it
    public void UpperKeyLogic(int vk, bool shift, bool caps, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.IsUpperKey(vk, shift, caps));

    [Fact]
    public void ConvertedWordKeepsTypedCasePerLetter()
    {
        // "GhBdtn" typed with a mix of Shift/CapsLock states retypes as
        // "ПрИвет" — exactly the case of each key, nothing added
        var word = new (int, bool)[] { ('G', true), ('H', false), ('B', true), ('D', false), ('T', false), ('N', false) };
        Assert.Equal("ПрИвет", LayoutSwitcher.WordText(word, english: false, take: 6));
        var caps = new (int, bool)[] { ('G', true), ('H', true), ('B', true), ('D', true), ('T', true), ('N', true) };
        Assert.Equal("ПРИВЕТ", LayoutSwitcher.WordText(caps, english: false, take: 6));
        var lower = new (int, bool)[] { ('G', false), ('H', false), ('B', false), ('D', false), ('T', false), ('N', false) };
        Assert.Equal("привет", LayoutSwitcher.WordText(lower, english: false, take: 6));
    }

    [Fact]
    public void BuiltInDictionaryIsLoaded() =>
        // ~899k Russian + ~88k English word forms in the embedded resource
        Assert.True(LayoutSwitcher.DictionaryWordCount > 200_000,
            $"dictionary has only {LayoutSwitcher.DictionaryWordCount} words");

    [Theory]
    // the packed (front-coded, sparse-index) dictionary answers exactly like
    // the unpacked word lists did: real words in, gibberish and the other
    // language's words out, including the very first and last entries
    [InlineData("клавиатура", false, true)]
    [InlineData("работа", false, true)]
    [InlineData("абажур", false, true)]       // first Russian entry
    [InlineData("ёршик", false, true)]
    [InlineData("ёршику", false, true)]       // last Russian entry
    [InlineData("ркф", false, false)]
    [InlineData("windows", false, false)]
    [InlineData("windows", true, true)]
    [InlineData("hello", true, true)]
    [InlineData("aa", true, true)]            // first English entry
    [InlineData("zzz", true, true)]           // last English entry
    [InlineData("qwertyuiop", true, false)]
    [InlineData("привет", true, false)]
    [InlineData("", true, false)]
    [InlineData("", false, false)]
    public void PackedDictionaryMembership(string word, bool english, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.IsDictionaryWord(word, english));
}
