using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Punto-style automatic layout switching: a word typed in the wrong layout ("ghbdtn" instead of
/// "привет", "руддщ" instead of "hello") is fixed the moment the word ends (space, Enter, tab,
/// punctuation): the island deletes it, switches the keyboard layout and types it again correctly.
/// Only the Russian/English pair, only in other programs (never in Lagoon itself, never in
/// password fields), and only when the word clearly looks like the other language — a list of
/// common words, built-in Russian/English dictionaries (~232k words, embedded compressed)
/// and a plausibility check, so correct text is left alone.
/// </summary>
public static class LayoutSwitcher
{
    // ------------------------------------------------------------------ the word check (pure, tested)

    // Common words typed in the wrong layout: TypedInEnglish holds what appears on screen when a
    // Russian word is typed with the English layout active, and vice versa.
    private static readonly HashSet<string> TypedInEnglish = new()
    {
        "'nb", "'nf", "'nj", "'njn", ",elen", ",eltn", ",f,eirf", ",f,jxrf",
        ",hfn", ",hfnm", ",jkmijq", ",jkmit", ",jkmybwf", ",jktpym", ",jkty", ",jufnsq",
        ",kb;t", ",s", ",scnhj", ",scnhsq", ",sk", ",skb", ",skf", ",skj",
        ",snm", ",t;fnm", ",tlysq", ",tpjgfcysq", ";bd", ";bdjn", ";bdjnyjt", ";bnm",
        ";bpym", ";lfnm", ";t", ";tkeljr", ";tyf", ";tyobyf", "[e;t", "[elibq",
        "[fhfrnth", "[jhjibq", "[jhjij", "[jkjlysq", "[jlbnm", "[jnm", "[jntnm", "[jnz",
        "[jpzby", "[jpzqrf", "[kt,", "ajnj", "bcxtpfnm", "bkb", "blnb", "bltz",
        "bp", "bpdbyb", "buhf", "buhfnm", "bvtyyj", "byjulf", "bynthtcysq", "c.hghbp",
        "cbkmysq", "cbltnm", "cbufhtnf", "cdbymz", "cdj,jlf", "cdj,jlty", "cdjq", "cdtnksq",
        "cegth", "cel", "cf[fh", "cfl", "cflbnmcz", "cfv", "cfvf", "cfvsq",
        "cgbyf", "cgfcb,j", "cgfkmyz", "cgfnm", "cghfibdfnm", "cgtwbfkmyj", "cj", "cj,frf",
        "cjcnjznm", "cjctl", "cjdctv", "cjj,otybt", "cjkm", "cjkywt", "cjr", "cjukfcty",
        "cjy", "ckbirjv", "ckeifnm", "ckeifq", "ckexfnmcz", "ckexfqyj", "ckf,sq", "ckj;yj",
        "ckjdj", "ckjy", "cksifnm", "cktle.obq", "cltkfnm", "cneltyn", "cnfhsq", "cnfnm",
        "cnhbv", "cnhf[", "cnhfyf", "cnjbnm", "cnjg", "cnjznm", "cntyf", "crfpfnm",
        "crjhj", "crjkmrj", "csh", "csy", "ctcnhf", "cthdth", "cthlwt", "ctkj",
        "ctqxfc", "ctreylf", "ctujlyz", "ctvmz", "cvjnhb", "cvjnhtnm", "cvt[", "cvtiyjq",
        "cxfcnkbd", "cxfcnmt", "cybvfnm", "cyfxfkf", "cytu", "dblbim", "dbltj", "dbltnm",
        "dblyj", "dbyj", "dbyjdfn", "dc`", "dcnfdfnm", "dcnhtxfnmcz", "dct", "dctulf",
        "dcz", "df;yj", "df;ysq", "dfc", "dfi", "dfv", "dfyyfz", "dghjxtv",
        "dhfx", "dhtvtyyj", "dhtvz", "djghjc", "djj,ot", "djkjcs", "djkr", "djlbntkm",
        "djlf", "djlrf", "djn", "djpdhfofnmcz", "djpvj;yj", "djqyf", "drk.xfnm", "ds",
        "ds[jlyst", "dsit", "dsrk.xfnm", "dtcm", "dtcmvf", "dthf", "dthysq", "dtlm",
        "dtnth", "dtxth", "dtxthbyrf", "dtxthjv", "dxthf", "dybvfntkmyj", "dyer", "dyexrf",
        "e,bhfnm", "e;t", "e[j", "e[jlbnm", "ecgt[", "ecnfk", "ecnfyjdrf", "ehjdtym",
        "ekbwf", "eks,rf", "elbdbntkmysq", "elfxb", "elfxf", "enhj", "enhjv", "enrf",
        "etp;fnm", "ex`,f", "exbnm", "exbnmcz", "exbntkm", "extybr", "fhvbz", "fkrjujkm",
        "flvby", "frrehfnyj", "frrfeyn", "gbcfnm", "gbdj", "gbnm", "gecnjq", "gecnm",
        "gentitcndjdfnm", "gfccf;bh", "gfer", "gfgf", "gfhjkm", "gfhr", "gfhtym", "gfktw",
        "ghb[jlbnm", "ghbdsxrf", "ghbdtn", "ghbhjlf", "ghbrjkmyj", "ghbtp;fnm", "ghfd", "ghfdbkmysq",
        "ghfdbntkmcndj", "ghfdj", "ghfdlf", "ghfplybr", "ghj,ktvf", "ghjabkm", "ghjbc[jlbnm", "ghjcbnm",
        "ghjcnb", "ghjcnj", "ghjlern", "ghjlfdfnm", "ghjlfdtw", "ghjnbd", "ghsufnm", "ghtpbltyn",
        "ghtrhfcyj", "gj", "gj'njve", "gj,tlbntkm", "gj,tlf", "gj;fkeqcnf", "gjcktlybq", "gjcnjzyyj",
        "gjdtltybt", "gjk", "gjkbwbz", "gjkexfnm", "gjkexfnmcz", "gjkt", "gjkysq", "gjlfhjr",
        "gjlheuf", "gjlj;lb", "gjllth;rf", "gjnjkjr", "gjnjv", "gjnjve", "gjp;t", "gjplhfdkz.",
        "gjql`v", "gjregfnm", "gjregfntkm", "gjrf", "gjrfpsdfnm", "gjujlf", "gjvjom", "gjvjufnm",
        "gjvybnm", "gjwtkeq", "gjxnb", "gjxtve", "gjybvfnm", "gjybvftim", "gjyznyj", "gjzdkznmcz",
        "gkfdfnm", "gkfnbnm", "gkfx", "gkfy", "gkj[jq", "gktxj", "gnbwf", "gthdsq",
        "gtnm", "gtxtym", "gxtkf", "hbcjdfnm", "herf", "hf,jnf", "hf,jnfnm", "hfccrfpsdfnm",
        "hfl", "hfleuf", "hflf", "hfljcnm", "hfls", "hfymit", "hjlbntkb", "hjn",
        "hs,f", "hsyjr", "ht,`yjr", "htitybt", "htlrj", "htpekmnfn", "htrf", "irjkf",
        "itz", "j,", "j,]zcyznm", "j,]znbt", "j,kfrj", "j,otcndj", "j,sxyj", "j,tpmzyf",
        "j,zpfntkmyj", "j,zpfy", "jabwbfyn", "jakfqy", "jcj,tyyj", "jcnfdfnmcz", "jcnjhj;yj", "jdwf",
        "jgfcysq", "jib,rf", "jktym", "jltdfnmcz", "jlyfrj", "jn", "jndtn", "jndtxfnm",
        "jngecr", "jnghfdkznm", "jnkbxyj", "jnls[fnm", "jnrelf", "jnrhsdfnm", "jnrhsnsq", "jnyjitybt",
        "jpthj", "jrtfy", "jryj", "jujhjl", "jxtym", "jy", "jyb", "jyf",
        "jyj", "jykfqy", "k.,bnm", "k.,jdm", "k.,jq", "k.lb", "k`urbq", "k`urbt",
        "kb", "kb,j", "kbcf", "kbim", "kbwj", "kexit", "keyf", "kflyj",
        "kj,", "kj;bnmcz", "kj;m", "kj;ysq", "kjiflm", "kjuby", "kt;fnm", "ktc",
        "ktcnybwf", "ktd", "ktnfnm", "ktrfhcndj", "kzueirf", "ldthm", "leif", "levfnm",
        "lf", "lf;t", "lfdfnm", "lfdfq", "lfdyj", "lfkmit", "lhepmz", "lheu",
        "lheujq", "lj", "lj,hjt", "lj;lm", "ljdjkmyj", "ljdjkty", "ljhjuf", "ljk;ty",
        "ljk;yf", "ljk;ys", "ljkuj", "ljrnjh", "ljv", "ljxm", "ltdeirf", "ltdjxrf",
        "lthtdyz", "ltkfnm", "ltkj", "ltleirf", "ltnb", "ltym", "ltymub", "ly`v",
        "lzlz", "n.hmvf", "n`gksq", "n`nz", "n`vysq", "nb[bq", "nbuh", "ndjq",
        "nehbcn", "nen", "nf", "nfhfrfy", "nfr", "nfr;t", "nfrjq", "nfv",
        "nfywtdfnm", "nhelysq", "nj", "nj;t", "njdfh", "njkmrj", "njn", "njulf",
        "ns", "nt", "nt,t", "nt,z", "ntkj", "nz;`ksq", "o`rf", "pdjybnm",
        "pdjyjr", "pdtplf", "pe,", "pf", "pf,sdfnm", "pfdnhf", "pflfxf", "pflfybt",
        "pfnj", "pfntv", "pfrfyxbdfnm", "pfrhsdfnm", "pfrhsnsq", "pfrjy", "pfuheprf", "pfvtxfntkmyj",
        "pfxtv", "pfybvfnmcz", "pfyzn", "pfzw", "plhfdcndeqnt", "pljhjd", "pljhjdj", "pljhjdmt",
        "pvtz", "pyfnm", "pyftim", "pyfxbn", "rcnfnb", "rdfhnbhf", "re[yz", "rehbwf",
        "relf", "rf;lsq", "rfpfnmcz", "rfr", "rfrbt", "rfrfz", "rfrjq", "rfrjt",
        "rfyfk", "rhenj", "rhfcbdsq", "rhfqyt", "rhjdm", "rhscf", "rhsif", "rj",
        "rj;f", "rjat", "rjcnm", "rjhbljh", "rjhjdf", "rjhjxt", "rjirf", "rjkktuf",
        "rjktyj", "rjn", "rjnjhsq", "rjpf", "rjulf", "rjvfh", "rjvyfnf", "rjytxyj",
        "rkbtyn", "rkbvfn", "rkfcc", "rnj", "rybuf", "t[fnm", "t`", "tckb",
        "tcnm", "tlf", "to`", "tplbnm", "tuj", "tve", "ue,s", "uekznm",
        "uhecnm", "uheggf", "uhelm", "uhjpf", "uhjvrbq", "uhzpysq", "ujcelfhcndj", "ujcnb",
        "ujcnbyfz", "ujcnm", "ujdjhbnm", "ujhf", "ujhjl", "ujhkj", "ujhzxbq", "ujkjc",
        "ujkjdf", "ujkjlty", "ujnjd", "ujnjdbnm", "ukfdysq", "ukfp", "ult", "v`hnd",
        "vbh", "vbybcnh", "vbyenf", "ve;", "ve;xbyf", "ve[f", "vehfdtq", "vepsrf",
        "vfckj", "vfibyf", "vfkj", "vfkmxbr", "vfktymrbq", "vfufpby", "vfvf", "vj;tn",
        "vj;yj", "vj`", "vjb", "vjht", "vjkjljq", "vjkjrj", "vjkybz", "vjlthfnjh",
        "vjpu", "vjq", "vjvtyn", "vjxm", "vjz", "vsckm", "vsim", "vsiwf",
        "vsnm", "vtczw", "vtldtlm", "vtlktyyj", "vtlktyysq", "vtxnf", "vtymit", "vtyz",
        "vyjuj", "vyt", "vzcj", "vzurbq", "wtkm", "wtyf", "xbcnbnm", "xbcnsq",
        "xbnfnm", "xedcndj", "xfc", "xfcnj", "xfn", "xfq", "xnj", "xnj,",
        "xnj,s", "xtkjdtr", "xtq", "yb", "yb;t", "ybrjulf", "ye;yj", "ye;ysq",
        "yf", "yf[jlbnmcz", "yfc", "yfcnhjqrb", "yfcnhjtybt", "yfdthyjt", "yfghbvth", "yfhjl",
        "yfi", "yflj", "yflt;lf", "yfrjytw", "yfv", "yfxbyfnm", "yfxfkmybr", "yhfdbnmcz",
        "yjc", "yjdsq", "yjuf", "yjxm", "yjxm.", "yt", "yt,j", "ytdjpvj;yj",
        "ytghfdbkmysq", "ythd", "ytkmpz", "ytltkz", "zhrbq", "zpsr", "zqwj",
        // frequent words the dictionaries do not carry (че, щас, буду, может…)
        // and a few more everyday forms; every typed form here was checked
        // against the English dictionary — none of them is an English word
        "xt", "ofc", ",ele", ",eltim", ",eltv", ",eltnt", "vjuen", "ltkf.",
        "ltkftn", "pyf.", "pyftn", "levf.", "levftn", "ujdjh.", "ujdjhbn",
        "crf;e", "lfqnt", "gkj[j", "yjdfz", "yjdjt", "lheufz", "lheujt",
        "nfrfz", "nfrjt", "rf;lfz", "vt;le",
    };

    private static readonly HashSet<string> TypedInRussian = new()
    {
        "агдд", "агттн", "адн", "адщцук", "акн", "акуу", "акшутв", "акшутвы",
        "акщь", "ауц", "афдыу", "аферук", "афкь", "афсу", "афые", "афьшдн",
        "ашду", "ашдь", "ашку", "ашкые", "аштв", "аштпук", "аштшыр", "ашыр",
        "ащгтв", "ащдвук", "ащддщц", "ащк", "ащкуруфв", "ащкуые", "ащкь", "ащщв",
        "ащщеифдд", "вкн", "вкщз", "вудуеу", "вфгпреук", "вфкл", "вфн", "вфтпукщгы",
        "вшааукуте", "вшв", "вшкен", "вщп", "вщуы", "вщцт", "вщцтдщфв", "вщщк",
        "гзвфеу", "гздщфв", "гпдн", "гтвук", "гыгфддн", "гыу", "гыуктфьу", "дгсл",
        "дгтп", "дуае", "дуе", "дуееук", "дуеы", "думуд", "дуп", "дуфкт",
        "дуыы", "дуыыщт", "дфгпр", "дфеук", "дфкпу", "дфтв", "дфые", "дшау",
        "дшееду", "дшзы", "дшлу", "дшму", "дшмук", "дшпре", "дштл", "дшту",
        "дшыеут", "дщгв", "дщд", "дщму", "дщпшт", "дщтп", "дщц", "дщще",
        "дщщл", "дщыу", "дщыук", "егкт", "еир", "екгу", "екн", "екуу",
        "еркуу", "еркщгпр", "еркщфе", "еру", "еруку", "ерун", "ерут", "ерушк",
        "еруыу", "еруь", "ерфе", "ерфт", "ерфтлы", "ерч", "ерштл", "ерштп",
        "ершы", "ерщгпре", "ерщыу", "еудд", "еуф", "еуфсрук", "еуфь", "ефдл",
        "ефиду", "ефлу", "ецщ", "ешкув", "ешьу", "ещвфн", "ещпуерук", "ещтпгу",
        "ещщ", "ещщер", "ещьщккщц", "зге", "здуфыу", "здфн", "здфнук", "здфсу",
        "здфте", "зды", "зкуеен", "зкшсу", "зкщ", "зкщашду", "зкщидуь", "зкщифидн",
        "зрщещ", "зрщту", "зукыщт", "зущзду", "зфзук", "зфке", "зфкен", "зфпу",
        "зфыыцщкв", "зшсегку", "зщште", "зщщк", "игн", "игын", "идщщв", "иец",
        "икуфв", "икфшт", "икшпре", "икщерук", "ину", "иуащку", "иудщц", "иуееук",
        "иуецуут", "иупшт", "иусфгыу", "иуут", "иуфгешагд", "иуые", "ифв", "ифин",
        "ифсл", "ифтфтф", "ишкв", "ишкервфн", "ишп", "ищвн", "ищер", "ищн",
        "ищту", "ищщл", "ищыы", "йгуые", "йгуыешщт", "йгшуе", "кгт", "крнерь",
        "кусушму", "куфв", "куфвн", "куфддн", "кфештп", "кфтл", "кфшт", "кшмук",
        "кшпре", "кшср", "кщфв", "кщщь", "лтуу", "лтщц", "лууз", "лштв",
        "лшыы", "мукн", "мукышщт", "мфсфешщт", "мшвущ", "мщшсу", "нуз", "нуфк",
        "нуфр", "нуы", "нуыеуквфн", "нщг", "нщгк", "нщгтп", "огые", "ощи",
        "пкуфе", "пкштв", "пкщгз", "пнь", "пп", "пуе", "пфьу", "пшму",
        "пще", "пщееф", "пщттф", "пщщв", "пщщвину", "ргп", "ргтпкн", "ргыифтв",
        "ргьфт", "руддщ", "рудз", "руку", "руфв", "руфке", "руфмн", "рфв",
        "рфззн", "рфкв", "рфму", "рфтв", "рфшк", "рфы", "ршпр", "ршы",
        "ршь", "рщгк", "рщгыу", "рщдшвфн", "рще", "рщц", "рщьу", "сдуфт",
        "сдщыу", "сдщыув", "скн", "сруул", "сруые", "срфе", "срфтпу", "срфттуд",
        "срфшк", "срфьзшщт", "сршдв", "сршт", "сфдд", "сфе", "сфк", "сфт",
        "сфьу", "сшен", "сщаауу", "сщгдв", "сщгтекн", "сщдв", "сщтпкфегдфешщты", "сщщд",
        "сщьзгеук", "сщьу", "тгьиук", "тукму", "тумук", "тусл", "туув", "туфк",
        "туц", "тфьу", "тшпре", "тшсу", "тщзу", "тщц", "тщщи", "тщыу",
        "уккщк", "умукн", "умут", "умутштп", "уну", "утв", "уфк", "уфкер",
        "уфср", "уфын", "учфь", "учфьзду", "уьзен", "уя", "фаеук", "фаеуктщщт",
        "фвв", "фвьшт", "фдд", "фдкуфвн", "фдцфны", "фдщтп", "фдыщ", "фззду",
        "фищге", "фку", "фкщгтв", "фкь", "фпфшт", "фссщгте", "фтв", "фтн",
        "фтпкн", "фтшьфд", "фтщерук", "фтыцук", "фцуыщьу", "фцфн", "фшк", "фыл",
        "фьфяштп", "цеа", "цз", "цкшеу", "цкщтп", "црн", "цруку", "црфе",
        "цршду", "цршср", "црщ", "црщыу", "црщь", "цудсщьу", "цуку", "цуте",
        "цуул", "цуулутв", "цуфл", "цфеср", "цфеук", "цфкь", "цфн", "цфте",
        "цфттф", "цфше", "цфы", "цшау", "цшдд", "цшер", "цшерщге", "цшт",
        "цштв", "цштвщц", "цштвщцы", "цшттук", "цщгдв", "цщкв", "цщкдв", "цщкл",
        "цщкые", "цщкыу", "цщц", "цщьфт", "швл", "шеы", "штеуктуе", "штеукуыештп",
        "штещ", "штыефдд", "шьзщкефте", "шьщ", "щаа", "щаадшту", "щаеут", "щге",
        "щгк", "щдв", "щерук", "щзут", "щкфтпу", "щлфн", "щмук", "щтдн",
        "щтдшту", "щту", "щцт", "щшд", "щьп", "ыгззщке", "ыгку", "ыгпфк",
        "ыгср", "ыгт", "ыдщц", "ыегвн", "ыегвуте", "ыекуфь", "ыекщтп", "ыефк",
        "ыефке", "ыешдд", "ыещз", "ыещкн", "ыещку", "ыещьфср", "ызн", "ызудд",
        "ызуфл", "ызщке", "ылн", "ылшдд", "ылшт", "ырн", "ыру", "ырщгдв",
        "ырщгдвук", "ырщз", "ырщке", "ырщц", "ысрщщд", "ытщц", "ыудд", "ыуе",
        "ыуеештпы", "ыукмук", "ыукшщгы", "ыусщтв", "ыутв", "ыутеутсу", "ыуу", "ыууь",
        "ыуф", "ыфау", "ыфв", "ыфде", "ыфму", "ыфн", "ыфц", "ыфшв",
        "ыфьу", "ышеу", "ышыеук", "ыщае", "ыщгтв", "ыщккн", "ыщт", "ыщтп",
        "ыщщт", "ыщьу", "ыщьуерштп", "ыщьуешьуы", "ыьфдд", "ыьшду", "ьгср", "ьгые",
        "ьгысду", "ьгышс", "ьнер", "ьут", "ьуфе", "ьуфт", "ьуыыфпу", "ьфву",
        "ьфеср", "ьфклуе", "ьфлу", "ьфн", "ьфниу", "ьфт", "ьфтн", "ьшдл",
        "ьшпре", "ьштгеу", "ьшыышщт", "ьщвукфещк", "ьщгер", "ьщгтефшт", "ьщерук", "ьщктштп",
        "ьщку", "ьщму", "ьщмшу", "ьщтер", "ьщтун", "ьщщт", "ьщые", "ьщьуте",
    };

    private const string EnVowels = "aeiou";
    private const string RuVowels = "аеёиоуыэюя";
    private const string EnConsonants = "bcdfghjklmnpqrstvwxyz";
    private const string RuConsonants = "бвгджзйклмнпрстфхцчшщ";

    // letter pairs that (almost) never occur in real words of the language
    private static readonly string[] RuImpossible =
        { "жы", "шы", "чы", "щы", "цы", "чя", "щя", "чю", "щю", "ъъ", "ьъ", "ъь", "цщ", "йы", "йэ" };
    private static readonly string[] EnImpossible =
        { "zx", "xz", "qj", "jq", "vx", "xv", "zq", "qz", "jx", "xj", "wq", "qw",
          "bq", "bx", "bz", "cb", "cf", "cg", "cj", "cm", "cp", "cq", "cv", "cx",
          "dq", "dx", "dz", "fq", "fx", "fz", "gq", "gx", "gz", "hx", "hz",
          "jb", "jc", "jd", "jf", "jg", "jh", "jk", "jl", "jm", "jn", "jp", "jr", "js", "jt", "jv", "jw", "jz",
          "kq", "kx", "kz", "mq", "mx", "mz", "nq", "nx", "nz", "pq", "px", "pz",
          "sx", "tq", "tx", "tz", "vb", "vc", "vd", "vf", "vg", "vh", "vj", "vk", "vl", "vm", "vn", "vp", "vq", "vt", "vw", "vz",
          "wx", "wz", "xb", "xc", "xd", "xf", "xg", "xh", "xk", "xl", "xn", "xp", "xq", "xr", "xs", "xt", "xv", "xw",
          "yq", "yx", "yz", "zb", "zc", "zd", "zf", "zg", "zh", "zj", "zk", "zm", "zn", "zp", "zq", "zr", "zs", "zt", "zv", "zw" };
    // rare but possible pairs: a small penalty, they add up in gibberish ("gecnm" = пусть)
    private static readonly string[] RuRare =
        { "бщ", "вщ", "гщ", "дщ", "жщ", "зщ", "кщ", "мщ", "пщ", "фщ", "хщ", "чщ", "шщ", "щщ" };
    private static readonly string[] EnRare = { "cn", "nm" };

    // Forms that must never convert, whatever the dictionaries and the
    // plausibility check say: abbreviations and chat slang people write as-is.
    // Several really were being "fixed" before this list grew: "пк" -> "gr",
    // "тг" -> "nu", "вк" -> "dr", "дс" -> "lc", "впн" -> "dgy", "vk" -> "мл",
    // "pls" -> "зды", "wtf" -> "цеа", "afk" -> "фал" (the other reading is a
    // dictionary word, or the typed form looks like gibberish). The rest are
    // already safe today and are listed so a dictionary update cannot break
    // them. Deliberately NOT here: "ds"/"tt"/"yt" typed in English — those
    // are "вы"/"ее"/"не" typed in the wrong layout far more often than they
    // are Discord/TikTok/YouTube, so the conversion wins; anyone who really
    // writes them can add them to their own list in Settings.
    private static readonly HashSet<string> NeverConvert = new()
    {
        // real words whose other-layout reading is also a real word
        "туче", "ок", "ща", "мда", "рук", "vs", "dj",
        // Russian: platforms, tech and gaming abbreviations
        "пк", "тг", "вк", "дс", "тт", "ии", "впн", "днс", "пдф", "фпс",
        "юсб", "ссд", "озу", "цп", "хп", "мп", "лвл", "кд",
        // Russian: chat slang and shortenings
        "гг", "ггвп", "лол", "кек", "имхо", "рофл", "лмао", "кринж", "вайб",
        "хайп", "мем", "нуб", "афк", "омг", "изи", "спс", "пж", "хз", "мб",
        "кст", "крч", "норм", "плиз", "сорри", "го", "чо", "ага", "угу",
        "лан", "пон", "жиза", "имба", "ору", "ахах",
        // English: platforms, tech and gaming abbreviations
        "pc", "tg", "vk", "ai", "vpn", "dns", "pdf", "fps", "usb", "ssd",
        "cpu", "gpu", "ram", "ip", "qr", "dm", "vc",
        // English: chat slang and shortenings
        "gg", "ggwp", "glhf", "lol", "kek", "imho", "rofl", "lmao", "cringe",
        "meme", "vibe", "hype", "noob", "bro", "pls", "plz", "thx", "sry",
        "btw", "fyi", "idk", "omg", "wtf", "tbh", "afk", "ez", "ok", "hi", "yo",
    };

    // The user's own never-convert words (Settings > Behavior). The hook runs
    // on its own thread while the settings UI edits the list, so the list is
    // published as an immutable snapshot: a new set is built and the volatile
    // reference swapped, the hook only ever reads a whole, finished set.
    private static volatile HashSet<string> _userNeverConvert = new();

    /// <summary>One exception word as stored and compared: trimmed, lower case.</summary>
    internal static string NormalizeNeverConvertWord(string? word) =>
        (word ?? "").Trim().ToLowerInvariant();

    /// <summary>Replace the user's exception words (empty entries and duplicates drop out).</summary>
    internal static void SetUserNeverConvert(IEnumerable<string>? words)
    {
        var set = new HashSet<string>();
        if (words != null)
            foreach (var word in words)
            {
                var normalized = NormalizeNeverConvertWord(word);
                if (normalized.Length > 0) set.Add(normalized);
            }
        _userNeverConvert = set;   // one atomic swap; the old set is never mutated
    }

    /// <summary>Built-in or user exception: this exact form, as typed, is left alone.</summary>
    internal static bool IsNeverConvert(string typed) =>
        NeverConvert.Contains(typed) || _userNeverConvert.Contains(typed);

    internal static int BuiltInNeverConvertCount => NeverConvert.Count;

    // Built-in dictionaries of correct words: ~146k Russian and ~86k English
    // (Hunspell word lists, see THIRD-PARTY-NOTICES.md), front-coded and
    // gzipped into an embedded resource (~0.5 MB). Loaded once, lazily, on
    // the first word check; if anything goes wrong the lists stay empty and
    // the common-word lists plus the plausibility check still work.
    //
    // The words are NOT unpacked into 232k strings (that was ~11 MB of RAM
    // for a word check that runs once per typed word). The decompressed
    // front-coded bytes stay as they are (~1.8 MB for both languages) with
    // a sparse index: every 128th word decoded, so a lookup binary-searches
    // the index and then decodes at most 128 entries. Same answers, about
    // 9 MB less memory.
    private static readonly Lazy<(WordList Ru, WordList En)> DictionaryWords =
        new(LoadDictionaryWords);

    internal static int DictionaryWordCount =>
        DictionaryWords.Value.Ru.Count + DictionaryWords.Value.En.Count;

    private static bool IsKnownWord(string word, bool english) =>
        (english ? DictionaryWords.Value.En : DictionaryWords.Value.Ru).Contains(word);

    /// <summary>Dictionary membership, for tests.</summary>
    internal static bool IsDictionaryWord(string word, bool english) => IsKnownWord(word, english);

    private static (WordList Ru, WordList En) LoadDictionaryWords()
    {
        try
        {
            using var resource = typeof(LayoutSwitcher).Assembly
                .GetManifestResourceStream("Lagoon.layout-words.gz");
            if (resource == null) return (WordList.Empty, WordList.Empty);
            using var gzip = new GZipStream(resource, CompressionMode.Decompress);
            // presized: growing by doubling would copy the ~1.8 MB several times
            // and leave the freed pages in the working set
            using var buffer = new MemoryStream(2_000_000);
            gzip.CopyTo(buffer);
            var data = buffer.ToArray();
            // header: "LGWD1" + int32 ru count + int32 en count, then
            // front-coded entries (prefix byte length, suffix byte length, suffix),
            // each list in ordinal order
            int pos = 5;
            int ruCount = BitConverter.ToInt32(data, pos); pos += 4;
            int enCount = BitConverter.ToInt32(data, pos); pos += 4;
            var ru = new WordList(data, ref pos, ruCount);
            var en = new WordList(data, ref pos, enCount);
            return (ru, en);
        }
        catch (Exception ex)
        {
            Log.Write("layout switcher dictionary: " + ex.Message);
            return (WordList.Empty, WordList.Empty);
        }
    }

    /// <summary>One front-coded word list kept in its packed byte form (see above).</summary>
    private sealed class WordList
    {
        internal static readonly WordList Empty = new();

        private const int BlockSize = 128;
        private readonly byte[] _data;
        private readonly int[] _blockOffsets;   // byte offset of each block's first entry
        private readonly string[] _blockWords;  // that first entry, decoded, for binary search
        internal int Count { get; }

        private WordList()
        {
            _data = [];
            _blockOffsets = [];
            _blockWords = [];
        }

        internal WordList(byte[] data, ref int pos, int count)
        {
            _data = data;
            Count = count;
            var offsets = new List<int>((count + BlockSize - 1) / BlockSize);
            var words = new List<string>(offsets.Capacity);
            // two reused buffers, swapped: allocating a fresh byte[] per word
            // (232k of them) churned the GC heap at warmup and the touched
            // pages stayed in the working set long after
            var current = new byte[64];
            var next = new byte[64];
            int currentLength = 0;
            for (int i = 0; i < count; i++)
            {
                if (i % BlockSize == 0) offsets.Add(pos);
                int prefix = data[pos++];
                int suffixLength = data[pos++];
                int length = prefix + suffixLength;
                if (next.Length < length) next = new byte[length * 2];
                Array.Copy(current, next, prefix);
                Array.Copy(data, pos, next, prefix, suffixLength);
                pos += suffixLength;
                (current, next) = (next, current);
                currentLength = length;
                if (i % BlockSize == 0) words.Add(Encoding.UTF8.GetString(current, 0, currentLength));
            }
            _blockOffsets = offsets.ToArray();
            _blockWords = words.ToArray();
        }

        internal bool Contains(string word)
        {
            if (Count == 0 || word.Length == 0) return false;
            int block = Array.BinarySearch(_blockWords, word, StringComparer.Ordinal);
            if (block >= 0) return true;
            block = ~block - 1;
            if (block < 0) return false;
            // decode this block from its first word; entries are ordinal-sorted,
            // so the first word past the target ends the search
            int pos = _blockOffsets[block];
            var current = Encoding.UTF8.GetBytes(_blockWords[block]);
            int inBlock = Math.Min(BlockSize, Count - block * BlockSize);
            for (int i = 0; i < inBlock; i++)
            {
                if (i > 0)
                {
                    int prefix = _data[pos++];
                    int suffixLength = _data[pos++];
                    var bytes = new byte[prefix + suffixLength];
                    Array.Copy(current, bytes, prefix);
                    Array.Copy(_data, pos, bytes, prefix, suffixLength);
                    pos += suffixLength;
                    current = bytes;
                }
                else
                {
                    pos += 2 + _data[pos + 1];   // skip the first entry: header + suffix
                }
                int cmp = string.CompareOrdinal(Encoding.UTF8.GetString(current), word);
                if (cmp == 0) return true;
                if (cmp > 0) return false;
            }
            return false;
        }
    }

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
        foreach (var pair in english ? EnRare : RuRare)
            if (word.Contains(pair)) penalty += 2;
        return penalty;
    }

    /// <summary>
    /// Should this word be retyped in the other layout? <paramref name="typed"/> is what is on
    /// screen (lowercase), <paramref name="candidate"/> the same keys read in the other layout.
    /// </summary>
    internal static bool ShouldConvert(string typed, string candidate, bool typedEnglish)
    {
        if (typed.Length < 2) return false;
        // Exceptions win over everything, including the common-word lists: a
        // word the user put on their own list ("ds" for Discord) is theirs,
        // even though "ds" usually means "вы" typed in the wrong layout.
        if (IsNeverConvert(typed)) return false;
        // Common words convert at any length ("ns" = ты, "еру" = the). This list
        // wins over the dictionaries: "ns"/"bp"/"kb" are also obscure English
        // abbreviations, but typed in a chat they mean ты/из/ли.
        if ((typedEnglish ? TypedInEnglish : TypedInRussian).Contains(typed)) return true;
        // A word that exists in the typed language is correct text — never touch
        // it ("hello", "privet", "her" is not "рук" mistyped, "работа" stays).
        if (IsKnownWord(typed, typedEnglish)) return false;
        // The other-layout reading is a real word and the typed form is not:
        // a layout mistake, even when the typed form looks plausible
        // ("rkfdbfnehf" = клавиатура, "цштвщцы" = windows).
        if (IsKnownWord(candidate, !typedEnglish)) return true;
        // Neither side is in a dictionary (slang, names, rare forms):
        // fall back to plausibility, which needs at least three letters.
        if (typed.Length < 3) return false;
        int typedPenalty = Penalty(typed, typedEnglish);
        int candidatePenalty = Penalty(candidate, !typedEnglish);
        return candidatePenalty <= 3 && typedPenalty - candidatePenalty >= 3;
    }

    /// <summary>A word we are sure about: a common mistyping, or a dictionary
    /// word in the other layout whose typed form is not a word itself.</summary>
    private static bool IsKnownMistyping(string typed, string candidate, bool typedEnglish) =>
        !IsNeverConvert(typed)
        && ((typedEnglish ? TypedInEnglish : TypedInRussian).Contains(typed)
            || (!IsKnownWord(typed, typedEnglish)
                && IsKnownWord(candidate, !typedEnglish)));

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
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam, LParam;
        public uint Time;
        public int X, Y;
    }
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
    private static Thread? _thread;
    private static uint _threadId;
    private static readonly List<(int Vk, bool Upper)> _word = new();
    private static IntPtr _wordWindow, _wordFocus;
    private static bool _caps;   // tracked from the hook itself: GetKeyState is per-thread-queue

    public static bool Running => _thread != null;

    public static void Start()
    {
        if (Running) return;
        SetUserNeverConvert(Settings.Current.LayoutNeverConvertWords);
        // Warm the dictionaries up NOW, on a background thread. The first word
        // check used to decompress and index 232k words inside the keyboard
        // hook callback itself — Windows silently drops a low-level hook whose
        // callback runs too long, and the switcher then never fired again
        // (gecnm, nj;t, nfv all stayed as typed). The hook must only ever do
        // the cheap lookup.
        _ = Task.Run(() =>
        {
            try
            {
                _ = DictionaryWordCount;
                // the decompress/index peak is over: hand its pages back now
                // instead of letting them sit in the working set all day
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }
            catch (Exception ex) { Log.Write("layout switcher dictionary warmup: " + ex.Message); }
        });
        _caps = (GetKeyState(VK_CAPITAL) & 1) != 0;
        // The hook lives on its own thread with its own message loop: if the island's UI thread
        // stalls on animation, Windows would silently drop a hook installed there (hook timeout).
        _thread = new Thread(HookThread) { IsBackground = true, Name = "Lagoon layout switcher" };
        _thread.Start();
    }

    private static void HookThread()
    {
        _threadId = GetCurrentThreadId();
        _proc = HookCallback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            Log.Write("layout switcher: hook failed");
            _thread = null;
            return;
        }
        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _proc = null;
        _word.Clear();
        _thread = null;   // a dead hook thread must not block a later Start()
    }

    public static void Stop()
    {
        if (!Running) return;
        PostThreadMessage(_threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
        _thread = null;
    }

    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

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
        if (vk == VK_CAPITAL) { _caps = !_caps; return false; }
        if (vk is VK_SHIFT or 0xA0 or 0xA1) return false;   // modifiers alone change nothing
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
        // clicked or tabbed into another field (a zero focus means "unknown", not "changed":
        // some programs report it intermittently and must not wipe the word being typed)
        if (fg != _wordWindow || (focus != IntPtr.Zero && _wordFocus != IntPtr.Zero && focus != _wordFocus))
        {
            _word.Clear();
            _wordWindow = fg;
        }
        if (focus != IntPtr.Zero) _wordFocus = focus;

        if (LetterKeys.TryGetValue(vk, out var letters))
        {
            bool upper = Down(VK_SHIFT) || (vk is >= 'A' and <= 'Z' && _caps);
            _word.Add((vk, upper));
            if (_word.Count > 64) _word.Clear();   // not a word any more
            return false;
        }

        // anything else ends the word
        var word = _word.ToArray();
        _word.Clear();
        if (word.Length < 2) return false;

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
        bool known = !IsNeverConvert(typed)
            && (typedEnglish ? TypedInEnglish : TypedInRussian).Contains(typed);
        if (!known && take > 2 && IsLayoutPunctuation(word[^1].Vk, typedEnglish))
        {
            string trimmedTyped = WordText(word, typedEnglish, take - 1).ToLowerInvariant();
            string trimmedCandidate = WordText(word, !typedEnglish, take - 1).ToLowerInvariant();
            // the trimmed word is a known mistyping (a common word, or a real
            // dictionary word in the other layout that is not a word as typed)
            // and the whole thing is not: the last key was punctuation
            if (IsKnownMistyping(trimmedTyped, trimmedCandidate, typedEnglish)
                && !IsKnownMistyping(typed, candidate, typedEnglish))
            {
                take--;
                typed = trimmedTyped;
                candidate = trimmedCandidate;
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
        if (_caps) state[VK_CAPITAL] = 0x01;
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
