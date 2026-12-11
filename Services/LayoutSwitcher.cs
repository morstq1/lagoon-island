using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Punto-style automatic layout switching: a word typed in the wrong layout ("ghbdtn" instead of
/// "привет", "руддщ" instead of "hello") is fixed the moment the word ends (space, Enter, tab,
/// punctuation): the island deletes it, switches the keyboard layout and types it again correctly.
/// Only the Russian/English pair, only in other programs (never in Lagoon itself, never in
/// password fields), and only when the word clearly looks like the other language — a built-in
/// list of common words plus a plausibility check, so correct text is left alone.
/// </summary>
public static class LayoutSwitcher
{
    // ------------------------------------------------------------------ the word check (pure, tested)

    // Common words typed in the wrong layout: TypedInEnglish holds what appears on screen when a
    // Russian word is typed with the English layout active, and vice versa.
    private static readonly HashSet<string> TypedInEnglish = new()
    {
        "'nb", "'nf", "'nj", "'njn", ",elen", ",eltn", ",f,eirf", ",f,jxrf",
        ",hfn", ",hfnm", ",jkmijq", ",jkmit", ",jkmybwf", ",jktpym", ",jufnsq", ",kb;t",
        ",scnhj", ",scnhsq", ",sk", ",skb", ",skf", ",skj", ",snm", ",t;fnm",
        ",tlysq", ",tpjgfcysq", ";bdjn", ";bdjnyjt", ";bnm", ";bpym", ";lfnm", ";tkeljr",
        ";tyf", ";tyobyf", "[e;t", "[elibq", "[fhfrnth", "[jhjibq", "[jhjij", "[jkjlysq",
        "[jlbnm", "[jntnm", "[jpzby", "[jpzqrf", "[kt,", "ajnj", "bcxtpfnm", "blnb",
        "bltz", "bpdbyb", "buhf", "buhfnm", "byjulf", "bynthtcysq", "c.hghbp", "cbkmysq",
        "cbltnm", "cbufhtnf", "cdbymz", "cdj,jlf", "cdjq", "cdtnksq", "cel", "cf[fh",
        "cfl", "cflbnmcz", "cfvsq", "cgbyf", "cgfcb,j", "cgfkmyz", "cgfnm", "cghfibdfnm",
        "cgtwbfkmyj", "cj,frf", "cjcnjznm", "cjctl", "cjj,otybt", "cjkm", "cjkywt", "cjr",
        "cjy", "ckeifnm", "ckexfnmcz", "ckexfqyj", "ckf,sq", "ckj;yj", "ckjdj", "ckjy",
        "cksifnm", "cktle.obq", "cltkfnm", "cneltyn", "cnfhsq", "cnfnm", "cnhbv", "cnhf[",
        "cnhfyf", "cnjbnm", "cnjg", "cnjznm", "cntyf", "crfpfnm", "crjhj", "csh",
        "csy", "ctcnhf", "cthdth", "cthlwt", "ctkj", "ctqxfc", "ctreylf", "ctujlyz",
        "ctvmz", "cvjnhtnm", "cvt[", "cvtiyjq", "cxfcnmt", "cybvfnm", "cyfxfkf", "cytu",
        "dbltj", "dbltnm", "dblyj", "dbyj", "dcnfdfnm", "dcnhtxfnmcz", "dctulf", "df;yj",
        "df;ysq", "dfc", "dfi", "dfv", "dfyyfz", "dhfx", "dhtvtyyj", "dhtvz",
        "djghjc", "djkjcs", "djkr", "djlbntkm", "djlf", "djlrf", "djn", "djpdhfofnmcz",
        "djpvj;yj", "djqyf", "drk.xfnm", "ds[jlyst", "dsit", "dsrk.xfnm", "dthf", "dthysq",
        "dtlm", "dtnth", "dtxth", "dtxthbyrf", "dtxthjv", "dxthf", "dybvfntkmyj", "dyer",
        "dyexrf", "e,bhfnm", "e;t", "e[j", "e[jlbnm", "ecgt[", "ecnfyjdrf", "ehjdtym",
        "ekbwf", "eks,rf", "elbdbntkmysq", "elfxb", "elfxf", "enhj", "enhjv", "enrf",
        "etp;fnm", "ex`,f", "exbnm", "exbnmcz", "exbntkm", "extybr", "fhvbz", "fkrjujkm",
        "flvby", "frrehfnyj", "frrfeyn", "gbcfnm", "gbdj", "gbnm", "gecnjq", "gentitcndjdfnm",
        "gfccf;bh", "gfer", "gfgf", "gfhjkm", "gfhr", "gfhtym", "gfktw", "ghb[jlbnm",
        "ghbdsxrf", "ghbdtn", "ghbhjlf", "ghbtp;fnm", "ghfdbkmysq", "ghfdbntkmcndj", "ghfdj", "ghfdlf",
        "ghfplybr", "ghj,ktvf", "ghjabkm", "ghjbc[jlbnm", "ghjcbnm", "ghjcnb", "ghjcnj", "ghjlern",
        "ghjlfdfnm", "ghjlfdtw", "ghsufnm", "ghtpbltyn", "gj,tlbntkm", "gj,tlf", "gj;fkeqcnf", "gjcktlybq",
        "gjcnjzyyj", "gjdtltybt", "gjk", "gjkbwbz", "gjkexfnm", "gjkexfnmcz", "gjkt", "gjkysq",
        "gjlfhjr", "gjlheuf", "gjlj;lb", "gjllth;rf", "gjnjkjr", "gjnjv", "gjnjve", "gjp;t",
        "gjplhfdkz.", "gjql`v", "gjregfnm", "gjregfntkm", "gjrf", "gjrfpsdfnm", "gjujlf", "gjvjom",
        "gjvjufnm", "gjvybnm", "gjwtkeq", "gjybvfnm", "gjyznyj", "gjzdkznmcz", "gkfdfnm", "gkfnbnm",
        "gkfx", "gkfy", "gkj[jq", "gktxj", "gnbwf", "gthdsq", "gtnm", "gtxtym",
        "gxtkf", "hbcjdfnm", "herf", "hf,jnf", "hf,jnfnm", "hfccrfpsdfnm", "hfleuf", "hfljcnm",
        "hfymit", "hjlbntkb", "hjn", "hs,f", "hsyjr", "ht,`yjr", "htitybt", "htlrj",
        "htpekmnfn", "htrf", "irjkf", "itz", "j,]zcyznm", "j,]znbt", "j,kfrj", "j,otcndj",
        "j,sxyj", "j,tpmzyf", "j,zpfntkmyj", "jabwbfyn", "jakfqy", "jcnfdfnmcz", "jcnjhj;yj", "jdwf",
        "jgfcysq", "jib,rf", "jktym", "jltdfnmcz", "jndtn", "jndtxfnm", "jngecr", "jnghfdkznm",
        "jnls[fnm", "jnrhsdfnm", "jnrhsnsq", "jnyjitybt", "jpthj", "jrtfy", "jryj", "jujhjl",
        "jxtym", "jykfqy", "k.,bnm", "k.,jdm", "k.,jq", "k.lb", "k`urbq", "k`urbt",
        "kbcf", "kbwj", "kexit", "keyf", "kflyj", "kj,", "kj;bnmcz", "kj;m",
        "kj;ysq", "kjiflm", "kjuby", "kt;fnm", "ktc", "ktcnybwf", "ktd", "ktnfnm",
        "ktrfhcndj", "kzueirf", "ldthm", "leif", "levfnm", "lf;t", "lfdfnm", "lfdfq",
        "lfdyj", "lfkmit", "lhepmz", "lheu", "lheujq", "lj,hjt", "lj;lm", "ljhjuf",
        "ljkuj", "ljrnjh", "ljv", "ljxm", "ltdeirf", "ltdjxrf", "lthtdyz", "ltkfnm",
        "ltkj", "ltleirf", "ltnb", "ltym", "ltymub", "ly`v", "lzlz", "n.hmvf",
        "n`gksq", "n`nz", "n`vysq", "nb[bq", "nbuh", "ndjq", "nehbcn", "nfhfrfy",
        "nfr;t", "nfrjq", "nfywtdfnm", "nhelysq", "nj;t", "njdfh", "njkmrj", "njulf",
        "nt,t", "nt,z", "ntkj", "nz;`ksq", "o`rf", "pdjybnm", "pdjyjr", "pdtplf",
        "pe,", "pf,sdfnm", "pfdnhf", "pflfxf", "pflfybt", "pfntv", "pfrfyxbdfnm", "pfrhsdfnm",
        "pfrhsnsq", "pfrjy", "pfuheprf", "pfybvfnmcz", "pfzw", "plhfdcndeqnt", "pljhjdmt", "pvtz",
        "pyfnm", "rdfhnbhf", "re[yz", "rehbwf", "rf;lsq", "rfpfnmcz", "rfyfk", "rhfcbdsq",
        "rhjdm", "rhscf", "rhsif", "rj;f", "rjat", "rjcnm", "rjhbljh", "rjhjdf",
        "rjirf", "rjkktuf", "rjktyj", "rjn", "rjnjhsq", "rjpf", "rjulf", "rjvfh",
        "rjvyfnf", "rjytxyj", "rkbtyn", "rkbvfn", "rybuf", "t[fnm", "tcnm", "tlf",
        "to`", "tplbnm", "tuj", "tve", "ue,s", "uekznm", "uhecnm", "uheggf",
        "uhelm", "uhjpf", "uhjvrbq", "uhzpysq", "ujcelfhcndj", "ujcnb", "ujcnbyfz", "ujcnm",
        "ujdjhbnm", "ujhf", "ujhjl", "ujhkj", "ujhzxbq", "ujkjc", "ujkjdf", "ujnjdbnm",
        "ukfdysq", "ukfp", "vbh", "vbybcnh", "vbyenf", "ve;", "ve;xbyf", "ve[f",
        "vehfdtq", "vepsrf", "vfckj", "vfibyf", "vfkj", "vfkmxbr", "vfktymrbq", "vfufpby",
        "vfvf", "vj;tn", "vj;yj", "vj`", "vjb", "vjht", "vjkjljq", "vjkjrj",
        "vjkybz", "vjlthfnjh", "vjpu", "vjq", "vjvtyn", "vjxm", "vjz", "vsckm",
        "vsim", "vsiwf", "vsnm", "vtczw", "vtldtlm", "vtlktyyj", "vtlktyysq", "vtxnf",
        "vtymit", "vtyz", "vyjuj", "vyt", "vzcj", "vzurbq", "wtkm", "wtyf",
        "xbcnbnm", "xbcnsq", "xbnfnm", "xedcndj", "xfc", "xfcnj", "xfn", "xfq",
        "xtkjdtr", "yb;t", "ybrjulf", "ye;yj", "ye;ysq", "yf[jlbnmcz", "yfc", "yfcnhjqrb",
        "yfcnhjtybt", "yfdthyjt", "yfhjl", "yfi", "yflt;lf", "yfrjytw", "yfv", "yfxbyfnm",
        "yfxfkmybr", "yhfdbnmcz", "yjc", "yjdsq", "yjuf", "yjxm", "yjxm.", "yt,j",
        "ytdjpvj;yj", "ytghfdbkmysq", "ythd", "ytltkz", "zhrbq", "zpsr", "zqwj",
    };

    private static readonly HashSet<string> TypedInRussian = new()
    {
        "агдд", "агттн", "адн", "адщцук", "акн", "акуу", "акшутв", "акшутвы",
        "акщь", "ауц", "афдыу", "аферук", "афсу", "афые", "афьшдн", "ашду",
        "ашдь", "ашку", "ашкые", "аштв", "аштпук", "аштшыр", "ашыр", "ащгтв",
        "ащдвук", "ащддщц", "ащк", "ащкуруфв", "ащкуые", "ащкь", "ащщв", "ащщеифдд",
        "вкн", "вудуеу", "вфгпреук", "вфкл", "вфн", "вфтпукщгы", "вшааукуте", "вшв",
        "вшкен", "вщп", "вщуы", "вщцт", "вщцтдщфв", "вщщк", "гзвфеу", "гздщфв",
        "гпдн", "гтвук", "гыгфддн", "гыу", "гыуктфьу", "дгсл", "дгтп", "дуае",
        "дуееук", "дуеы", "думуд", "дуп", "дуфкт", "дуыы", "дуыыщт", "дфгпр",
        "дфеук", "дфкпу", "дфтв", "дфые", "дшау", "дшееду", "дшзы", "дшлу",
        "дшму", "дшмук", "дшпре", "дштл", "дшту", "дшыеут", "дщгв", "дщму",
        "дщпшт", "дщтп", "дщц", "дщщл", "дщыу", "дщыук", "егкт", "екгу",
        "екн", "екуу", "еркуу", "еркщгпр", "еркщфе", "еру", "еруку", "ерун",
        "ерут", "ерушк", "еруыу", "еруь", "ерфе", "ерфт", "ерфтлы", "ерштл",
        "ерштп", "ершы", "ерщгпре", "ерщыу", "еудд", "еуф", "еуфсрук", "еуфь",
        "ефдл", "ефиду", "ефлу", "ецщ", "ешкув", "ешьу", "ещвфн", "ещпуерук",
        "ещтпгу", "ещщ", "ещщер", "ещьщккщц", "зге", "здуфыу", "здфн", "здфнук",
        "здфсу", "здфте", "зкуеен", "зкшсу", "зкщашду", "зкщидуь", "зкщифидн", "зрщещ",
        "зрщту", "зукыщт", "зущзду", "зфзук", "зфке", "зфкен", "зфпу", "зфыыцщкв",
        "зшсегку", "зщште", "зщщк", "игн", "игын", "идщщв", "икуфв", "икфшт",
        "икшпре", "икщерук", "ину", "иуащку", "иудщц", "иуееук", "иуецуут", "иупшт",
        "иусфгыу", "иуут", "иуфгешагд", "иуые", "ифв", "ифин", "ифсл", "ифтфтф",
        "ишкв", "ишкервфн", "ишп", "ищвн", "ищер", "ищн", "ищту", "ищщл",
        "йгуые", "йгуыешщт", "йгшуе", "кгт", "крнерь", "кусушму", "куфв", "куфвн",
        "куфддн", "кфшт", "кшмук", "кшпре", "кшср", "кщфв", "кщщь", "лтуу",
        "лтщц", "лууз", "лштв", "лшыы", "мукн", "мукышщт", "мфсфешщт", "мшвущ",
        "мщшсу", "нуфк", "нуы", "нуыеуквфн", "нщг", "нщгк", "нщгтп", "огые",
        "ощи", "пкуфе", "пкщгз", "пнь", "пуе", "пфьу", "пшму", "пще",
        "пщщв", "пщщвину", "ргп", "ргтпкн", "ргыифтв", "ргьфт", "руддщ", "рудз",
        "рук", "руку", "руфв", "руфке", "руфмн", "рфв", "рфззн", "рфкв",
        "рфму", "рфтв", "рфшк", "рфы", "ршпр", "ршы", "ршь", "рщгк",
        "рщгыу", "рщдшвфн", "рще", "рщц", "рщьу", "сдуфт", "сдщыу", "сдщыув",
        "скн", "сруул", "сруые", "срфе", "срфтпу", "срфттуд", "срфшк", "срфьзшщт",
        "сршдв", "сршт", "сфдд", "сфе", "сфк", "сфт", "сфьу", "сшен",
        "сщаауу", "сщгдв", "сщгтекн", "сщдв", "сщтпкфегдфешщты", "сщщд", "сщьзгеук", "сщьу",
        "тгьиук", "тукму", "тумук", "тусл", "туув", "туфк", "туц", "тфьу",
        "тшпре", "тшсу", "тщц", "тщыу", "уккщк", "умукн", "умут", "умутштп",
        "уну", "утв", "уфк", "уфкер", "уфср", "уфын", "учфь", "учфьзду",
        "уьзен", "фаеук", "фаеуктщщт", "фвв", "фвьшт", "фдд", "фдкуфвн", "фдцфны",
        "фдщтп", "фдыщ", "фззду", "фищге", "фку", "фкщгтв", "фкь", "фпфшт",
        "фссщгте", "фтв", "фтн", "фтпкн", "фтшьфд", "фтщерук", "фтыцук", "фцуыщьу",
        "фцфн", "фшк", "фыл", "фьфяштп", "цкшеу", "цкщтп", "црн", "цруку",
        "црфе", "цршду", "цршср", "црщ", "црщыу", "црщь", "цудсщьу", "цуку",
        "цуте", "цуул", "цуулутв", "цуфл", "цфеср", "цфеук", "цфкь", "цфн",
        "цфте", "цфше", "цфы", "цшау", "цшдд", "цшер", "цшерщге", "цшт",
        "цштв", "цштвщц", "цштвщцы", "цшттук", "цщгдв", "цщкв", "цщкдв", "цщкл",
        "цщкые", "цщкыу", "цщьфт", "шеы", "штеуктуе", "штеукуыештп", "штещ", "штыефдд",
        "шьзщкефте", "щаа", "щаадшту", "щаеут", "щге", "щгк", "щдв", "щерук",
        "щзут", "щкфтпу", "щлфн", "щмук", "щтдн", "щтдшту", "щту", "щцт",
        "щшд", "ыгззщке", "ыгку", "ыгпфк", "ыгср", "ыгт", "ыдщц", "ыегвн",
        "ыегвуте", "ыекуфь", "ыекщтп", "ыефк", "ыефке", "ыешдд", "ыещз", "ыещкн",
        "ыещку", "ыещьфср", "ызн", "ызудд", "ызуфл", "ызщке", "ылн", "ылшт",
        "ырн", "ыру", "ырщгдв", "ырщгдвук", "ырщз", "ырщке", "ырщц", "ысрщщд",
        "ытщц", "ыудд", "ыуе", "ыуеештпы", "ыукмук", "ыукшщгы", "ыусщтв", "ыутв",
        "ыутеутсу", "ыуу", "ыууь", "ыуф", "ыфау", "ыфв", "ыфде", "ыфму",
        "ыфн", "ыфц", "ыфшв", "ыфьу", "ышеу", "ышыеук", "ыщае", "ыщгтв",
        "ыщккн", "ыщт", "ыщтп", "ыщщт", "ыщьу", "ыщьуерштп", "ыщьуешьуы", "ыьфдд",
        "ыьшду", "ьгср", "ьгые", "ьгысду", "ьгышс", "ьнер", "ьут", "ьуфе",
        "ьуфт", "ьуыыфпу", "ьфву", "ьфклуе", "ьфлу", "ьфн", "ьфниу", "ьфт",
        "ьфтн", "ьшдл", "ьшпре", "ьштгеу", "ьшыышщт", "ьщвукфещк", "ьщгер", "ьщгтефшт",
        "ьщерук", "ьщктштп", "ьщку", "ьщму", "ьщмшу", "ьщтер", "ьщтун", "ьщщт",
        "ьщые", "ьщьуте",
    };

    private const string EnVowels = "aeiou";
    private const string RuVowels = "аеёиоуыэюя";
    private const string EnConsonants = "bcdfghjklmnpqrstvwxyz";
    private const string RuConsonants = "бвгджзйклмнпрстфхцчшщ";

    // letter pairs that (almost) never occur in real words of the language
    private static readonly string[] RuImpossible =
        { "жы", "шы", "чы", "щы", "цы", "чя", "щя", "чю", "щю", "ъъ", "ьъ", "ъь" };
    private static readonly string[] EnImpossible =
        { "zx", "xz", "qj", "jq", "vx", "xv", "zq", "qz", "jx", "xj", "wq", "qw" };

    /// <summary>How implausible a word looks in its language. 0 = perfectly normal.</summary>
    internal static int Penalty(string word, bool english)
    {
        var vowels = english ? EnVowels : RuVowels;
        var consonants = english ? EnConsonants : RuConsonants;
        int penalty = 0, vowelCount = 0, run = 0, maxRun = 0;
        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];
            // English "y" is a vowel in "try"/"rhythm" — without this they look like mistyped Russian
            bool vowel = vowels.Contains(c) || (english && c == 'y' && i > 0);
            if (vowel) { vowelCount++; run = 0; }
            else if (consonants.Contains(c)) { run++; maxRun = Math.Max(maxRun, run); }
            else run = 0;   // ъ/ь and layout punctuation inside the word
        }
        if (vowelCount == 0) penalty += 10;
        else if (word.Length >= 4)
        {
            double ratio = (double)vowelCount / word.Length;
            if (ratio < 0.15 || ratio > 0.8) penalty += 2;
        }
        if (maxRun >= 5) penalty += 6;
        else if (maxRun == 4) penalty += 3;
        if (!english)
        {
            if (word[0] is 'ъ' or 'ы' or 'ь') penalty += 10;   // no Russian word starts like that
            for (int i = 0; i + 1 < word.Length; i++)
            {
                if (word[i] == 'ъ' && RuConsonants.Contains(word[i + 1])) penalty += 4;
                if (word[i + 1] == 'й' && RuConsonants.Contains(word[i])) penalty += 3;
            }
        }
        foreach (var pair in english ? EnImpossible : RuImpossible)
            if (word.Contains(pair)) penalty += 4;
        return penalty;
    }

    /// <summary>
    /// Should this word be retyped in the other layout? <paramref name="typed"/> is what is on
    /// screen (lowercase), <paramref name="candidate"/> the same keys read in the other layout.
    /// </summary>
    internal static bool ShouldConvert(string typed, string candidate, bool typedEnglish)
    {
        if (typed.Length < 3) return false;
        if ((typedEnglish ? TypedInEnglish : TypedInRussian).Contains(typed)) return true;
        int typedPenalty = Penalty(typed, typedEnglish);
        int candidatePenalty = Penalty(candidate, !typedEnglish);
        return candidatePenalty <= 2 && typedPenalty - candidatePenalty >= 4;
    }

    // ------------------------------------------------------------------ keyboard hook

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
    private const uint LLKHF_INJECTED = 0x10;
    private const int VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_ESCAPE = 0x1B;
    private const int VK_SPACE = 0x20, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;
    private const int VK_CAPITAL = 0x14, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;

    // virtual key -> the letter it produces in the English and the Russian layout (lowercase)
    private static readonly Dictionary<int, (char En, char Ru)> LetterKeys = BuildLetterKeys();

    private static Dictionary<int, (char, char)> BuildLetterKeys()
    {
        var map = new Dictionary<int, (char, char)>();
        const string en = "qwertyuiopasdfghjklzxcvbnm";
        const string ru = "йцукенгшщзфывапролдячсмить";
        for (int i = 0; i < en.Length; i++)
            map[char.ToUpperInvariant(en[i])] = (en[i], ru[i]);   // VK codes for letters are A-Z
        map[0xC0] = ('`', 'ё');   // VK_OEM_3
        map[0xDB] = ('[', 'х');   // VK_OEM_4
        map[0xDD] = (']', 'ъ');   // VK_OEM_6
        map[0xBA] = (';', 'ж');   // VK_OEM_1
        map[0xDE] = ('\'', 'э');  // VK_OEM_7
        map[0xBC] = (',', 'б');   // VK_OEM_COMMA
        map[0xBE] = ('.', 'ю');   // VK_OEM_PERIOD
        map[0xBF] = ('/', '.');   // VK_OEM_2: a dot in the Russian layout
        return map;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode, ScanCode, Flags, Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public RECT CaretRect;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint threadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[] layouts);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int ToUnicodeEx(uint vk, uint scan, byte[] keyState, [Out] char[] buffer, int size, uint flags, IntPtr layout);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public KEYBDINPUT Keyboard;
        public uint Padding1, Padding2;   // union tail (mouse/hardware input is larger)
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort Vk, Scan;
        public uint Flags, Time;
        public IntPtr ExtraInfo;
    }

    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x0002, KEYEVENTF_UNICODE = 0x0004;

    private static HookProc? _proc;          // kept alive while the hook is installed
    private static IntPtr _hook;
    private static readonly List<(int Vk, bool Upper)> _word = new();
    private static IntPtr _wordWindow, _wordFocus;

    public static bool Running => _hook != IntPtr.Zero;

    public static void Start()
    {
        if (Running) return;
        _proc = HookCallback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (!Running) Log.Write("layout switcher: hook failed");
    }

    public static void Stop()
    {
        if (!Running) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _proc = null;
        _word.Clear();
    }

    private static bool Down(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    private static IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0 || (wParam != WM_KEYDOWN && wParam != WM_SYSKEYDOWN))
            return CallNextHookEx(_hook, code, wParam, lParam);
        var key = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
        if ((key.Flags & LLKHF_INJECTED) != 0)   // our own retyping: never react to it
            return CallNextHookEx(_hook, code, wParam, lParam);
        try
        {
            if (HandleKey((int)key.VkCode, key.ScanCode))
                return (IntPtr)1;   // swallowed: the conversion retypes it
        }
        catch (Exception ex)
        {
            Log.Write("layout switcher: " + ex.Message);
            _word.Clear();
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    /// <summary>True when the key was swallowed because the word before it is being converted.</summary>
    private static bool HandleKey(int vk, uint scan)
    {
        if (vk is VK_SHIFT or 0xA0 or 0xA1 or VK_CAPITAL) return false;   // modifiers alone change nothing
        if (Down(VK_CONTROL) || Down(VK_MENU) || Down(VK_LWIN) || Down(VK_RWIN))
        {
            _word.Clear();   // shortcuts are not typing
            return false;
        }
        if (vk == VK_BACK)
        {
            if (_word.Count > 0) _word.RemoveAt(_word.Count - 1);
            return false;
        }
        if (vk is VK_ESCAPE or 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2E)
        {
            _word.Clear();   // navigation: the caret is somewhere else now
            return false;
        }

        var fg = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(fg, out uint pid);
        if (fg == IntPtr.Zero || pid == (uint)Environment.ProcessId)
        {
            _word.Clear();   // never inside Lagoon itself
            return false;
        }
        var focus = FocusedControl(thread);
        if (fg != _wordWindow || focus != _wordFocus)
        {
            _word.Clear();   // clicked or tabbed into another field
            _wordWindow = fg;
            _wordFocus = focus;
        }

        if (LetterKeys.TryGetValue(vk, out var letters))
        {
            bool upper = Down(VK_SHIFT) || (vk is >= 'A' and <= 'Z' && (GetKeyState(VK_CAPITAL) & 1) != 0);
            _word.Add((vk, upper));
            if (_word.Count > 64) _word.Clear();   // not a word any more
            return false;
        }

        // anything else ends the word
        var word = _word.ToArray();
        _word.Clear();
        if (word.Length < 3) return false;

        int lang = (int)((long)GetKeyboardLayout(thread) & 0xFFFF) & 0x3FF;
        bool typedEnglish = lang == 0x09;          // English (any variant)
        if (!typedEnglish && lang != 0x19) return false;   // only the Russian/English pair
        if (IsPasswordField(focus)) return false;

        // A trailing key that is punctuation in the typed layout but a letter in the other one
        // ("ghbdtn." / "руддщ,") is probably punctuation, not part of the word — unless the whole
        // thing is a known word ("[kt," = "хлеб"). Try the trimmed word first when it is known.
        int take = word.Length;
        string typed = WordText(word, typedEnglish, take).ToLowerInvariant();
        string candidate = WordText(word, !typedEnglish, take).ToLowerInvariant();
        bool known = (typedEnglish ? TypedInEnglish : TypedInRussian).Contains(typed);
        if (!known && take > 3 && IsLayoutPunctuation(word[^1].Vk, typedEnglish))
        {
            string trimmedTyped = WordText(word, typedEnglish, take - 1).ToLowerInvariant();
            if ((typedEnglish ? TypedInEnglish : TypedInRussian).Contains(trimmedTyped))
            {
                take--;
                typed = trimmedTyped;
                candidate = WordText(word, !typedEnglish, take).ToLowerInvariant();
                known = true;
            }
        }
        if (!known && !ShouldConvert(typed, candidate, typedEnglish)) return false;

        // convert: swallow the boundary key, delete the word, switch layout, retype it correctly
        string fixedWord = WordText(word, !typedEnglish, take);
        string tail = take < word.Length ? WordText(word, typedEnglish, word.Length)[take..] : "";
        SwitchLayout(fg, toRussian: typedEnglish);
        var inputs = new List<INPUT>();
        for (int i = 0; i < word.Length; i++) { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
        foreach (var c in fixedWord + tail) { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
        if (vk is VK_SPACE or VK_RETURN or VK_TAB)
        {
            inputs.Add(Key(vk, false)); inputs.Add(Key(vk, true));
        }
        else
        {
            var boundary = BoundaryChar(vk, scan, thread);
            if (boundary != '\0') { inputs.Add(Unicode(boundary, false)); inputs.Add(Unicode(boundary, true)); }
        }
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        return true;
    }

    private static string WordText((int Vk, bool Upper)[] word, bool english, int take)
    {
        var sb = new StringBuilder(take);
        for (int i = 0; i < take; i++)
        {
            var (en, ru) = LetterKeys[word[i].Vk];
            char c = english ? en : ru;
            sb.Append(word[i].Upper ? char.ToUpperInvariant(c) : c);
        }
        return sb.ToString();
    }

    /// <summary>A key that is punctuation in one layout and a letter in the other (`,` `.` `;` `'` `[` `]` `` ` ``).</summary>
    private static bool IsLayoutPunctuation(int vk, bool typedEnglish) =>
        typedEnglish && vk is 0xC0 or 0xDB or 0xDD or 0xBA or 0xDE or 0xBC or 0xBE;

    private static IntPtr FocusedControl(uint thread)
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(thread, ref info) ? info.Focus : IntPtr.Zero;
    }

    private static bool IsPasswordField(IntPtr focus)
    {
        if (focus == IntPtr.Zero) return false;
        var name = new StringBuilder(64);
        if (GetClassName(focus, name, name.Capacity) == 0) return false;
        const int GWL_STYLE = -16, ES_PASSWORD = 0x0020;
        return name.ToString() == "Edit" && (GetWindowLong(focus, GWL_STYLE) & ES_PASSWORD) != 0;
    }

    private static void SwitchLayout(IntPtr window, bool toRussian)
    {
        int count = GetKeyboardLayoutList(0, Array.Empty<IntPtr>());
        if (count <= 0) return;
        var layouts = new IntPtr[count];
        GetKeyboardLayoutList(count, layouts);
        int want = toRussian ? 0x19 : 0x09;
        foreach (var layout in layouts)
            if (((int)((long)layout & 0xFFFF) & 0x3FF) == want)
            {
                PostMessage(window, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, layout);
                return;
            }
        // target layout is not installed: the word is still fixed, the layout just stays
    }

    private static char BoundaryChar(int vk, uint scan, uint thread)
    {
        var state = new byte[256];
        if (Down(VK_SHIFT)) state[VK_SHIFT] = 0x80;
        if ((GetKeyState(VK_CAPITAL) & 1) != 0) state[VK_CAPITAL] = 0x01;
        var buffer = new char[4];
        int n = ToUnicodeEx((uint)vk, scan, state, buffer, buffer.Length, 0, GetKeyboardLayout(thread));
        return n == 1 ? buffer[0] : '\0';
    }

    private static INPUT Key(int vk, bool up) => new()
    {
        Type = INPUT_KEYBOARD,
        Keyboard = new KEYBDINPUT { Vk = (ushort)vk, Flags = up ? KEYEVENTF_KEYUP : 0 },
    };

    private static INPUT Unicode(char c, bool up) => new()
    {
        Type = INPUT_KEYBOARD,
        Keyboard = new KEYBDINPUT { Scan = c, Flags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) },
    };
}
