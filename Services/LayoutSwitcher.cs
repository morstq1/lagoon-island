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
/// common words, built-in Russian/English dictionaries (~987k word forms, embedded compressed)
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
        // strong language, slang and everyday forms the dictionaries do not
        // carry (typed forms only; checked against the English dictionary —
        // none of them is an English word, bar one rare homograph)
        ",kz", ",kznm", ",kzlm", ",kzlcrbq", ",kzlcndj", "yf[eq", "gj[eq", "[eq",
        "[ez", "[eqyz", "[eqy.", "[eqyb", "[eqkj", "[e`dsq", "[etdj", "[e`dj",
        "j[etnm", "j[etk", "j[etkf", "j[etkb", "j[etyyj", "j[etyysq", "yf[ez", "lj[ez",
        "yb[ez", "gbplf", "gbpltw", "gbplfnsq", "gbplfnj", "gbpl`;", "gbpltnm", "gbplbn",
        "gbplbim", "gbpl.r", "hfcgbplzq", "jgbpltytnm", "t,fnm", "t,fysq", "`,fysq", "t,fyensq",
        "`,yensq", "t,fyfn", "t,fkj", "t,fk", "t,`n", "t,en", "t,fibnm", "pft,fnm",
        "pft,fk", "pft,fkf", "pft,bcm", "ljt,fnmcz", "jn]t,bcm", "et,fnm", "et,jr", "e`,jr",
        "hfp]t,fnm", "c]t,fnmcz", "ghjt,fnm", "dst,fnm", "gjt,fnm", "yft,fnm", "gjl]t,fnm", "t,fnmcz",
        "t,exbq", "`,kz", "`gnf", "`,yenmcz", "ljk,j`,", "cerf", "cerb", "cere",
        "cexrf", "cexrb", "cexjyjr", "cexfhf", "velfr", "velfrb", "velbkf", "veltym",
        "ujdyj", "ujdy.r", "lthmvj", "pfkegf", "vfylf", "gbljh", "gbljhfc", "gtlbr",
        "ufyljy", "ujyljy", "ik.[f", "ik.[b", "ik.[e", "ik.irf", "[th", "[thyz",
        "[thy.", "yf[th", "gj[th", "[hty", "[htym", "yf[hty", "abuyz", "abuy.",
        "yfabu", "gjabu", "ljabuf", "ybabuf", "jabutnm", "jabutk", "jabutyyj", "jabutyysq",
        "rfgtw", "nhsyltw", "crjnbyf", "ndfhm", "vhfpm", "ehjl", "e,k.ljr", "cdjkjxm",
        "gflkf", "uyblf", "rjp`k", "rjptk", ";jgf", ";jgs", ";jge", ";jgjq",
        "pflybwf", "pflybwe", "chfnm", "pfchfytw", "chfysq", "chfyfz", "chfx", "j,jchfnmcz",
        "gjchfnm", "yfchfnm", "ccfnm", "ccsrey", ",ktdfnm", "lhjxbnm", "lhjxth", "nhf[fnm",
        "nhf[fnmcz", "lehfr", "lehf", "lehjxrf", "lt,bk", "blbjn", "rhtnby", "negjq",
        "negfz", "kj[", "xvj", "jncnjq", "kf;f", "aeakj", "idfkm", "lhzym",
        "ufljcnm", "ufl", "uflbyf", "pfhfpf", "x`hn", "xthn", "xj", "dfot",
        ",kby", ";tcnm", "ghbrjk", "rkfccyj", "yjhvfkmyj", "zcyj", "cksiyj", ";fkrj",
        "j,blyj", "cnhfiyj", "dtctkj", "uhecnyj", "crexyj", "bynthtcyj", "kturj", "nhelyj",
        "lfktrj", ",kbprj", "dscjrj", "ybprj", "ibhjrj", "eprj", "uke,jrj", "nfrbt",
        "lheubt", "rf;ljt", "rjnjhst", "rjnjhfz", "rjnjhjt", "cnfhfz", "vfktymrfz", "gkj[fz",
        "[jhjifz", ",jkmifz", "gthdfz", "dnjhfz", "nhtnmz", "gjcktlyzz", "cktle.ofz", "ukfdyfz",
        "df;yfz", "ye;yfz", "hfpyfz", "ltdxjyrf", "ltdxjyrb", "gfwfy", "gfwfys", "xedfr",
        "xedfrb", ",hfnfy", ",hfnbirf", "ctcnh`yrf", "lhe;bot", "rjhti", "ghbzntkm", "ltdeirb",
        "ht,znf", "inerf", "theylf", "xtge[f", "xeim", ",htl", "[jxtim", "ltkftim",
        "cksibim", "levftim", "k.,bim", ";l`im", "bl`im", "tltim", ";bd`im", "hf,jnftim",
        "exbimcz", "cnfhftimcz", "gsnftimcz", "cj,bhftimcz", ",jbimcz", "cvt`imcz", "eks,ftimcz", "elbdkztimcz",
        "crexftim", "dthbim", "gjvybim", "pf,sdftim", "ghtlcnfdkztim", "xedcndetim", "pfvtxftim", "cexmt",
        "pfkegs", "pfkegtym", "ufyljyf", "ujyljyf", "abuyb", "jabutkf", "uybls", "jdws",
        "rehbws", "pflybws", "pfchfyws", "chfyst", "hsufk", "lehs", "negst", "negbws",
        "uflf", "ufls", "uflbys", "hfletimcz", "pkbimcz", "joeoftim", "ukfdyst", "hfpyst",
        "gfge", "ghbzntkmybws", "gfhyb", "gfhybirb", "gfhybire", "ltdeire", "ltdeirfv", "inerb",
        "inere", "theyls", "theyle", "xeib", "rhenst", "uhecnyst", "uhecnb", "crexyst",
        "crerb", "crere", "kturbt", "nhelyst", "ibhbys", "ibhbye",
        // everyday inflected forms the dictionary bases do not carry (629 more, 2026-12-12;
        // every typed form checked against the English dictionary — none is an English word)
        "ghbdtncnde.", "plhfdcndeq", "edblbvcz", "cjpdjybvcz", "cgbitvcz", "yfgbie", "yfgbitim", "yfgbitn",
        "yfgbitv", "yfgbitnt", "yfgbien", "yfgbcfk", "yfgbcfkf", "yfgbcfkb", "gbie", "gbitim",
        "gbitn", "gbitv", "gbitnt", "gbien", "pdjy.", "pdjybim", "pdjybn", "pdjybv",
        "pdjybnt", "pdjyzn", "gjpdjyb", "gjpdjy.", "gjpdjybim", "gjpdjybn", "gjpdjybv", "gjpdjybnt",
        "gjpdjyzn", "gjpdjybk", "gjpdjybkf", "gjpdjybkb", ";le", ";l`n", ";l`v", ";l`nt",
        ";len", "gjlj;lbnt", "gjlj;le", "gjlj;l`im", "gjlj;l`n", "gjqle", "gjql`im", "gjql`n",
        "gjql`nt", "gjqlen", "ghbtle", "ghbtltim", "ghbtltn", "ghbtltv", "ghbtltnt", "ghbtlen",
        "ghbt[fk", "ghbt[fkf", "ghbt[fkb", "etle", "etltim", "etltn", "et[fk", "et[fkf",
        "et[fkb", "tle", "tltn", "tltv", "tltnt", "tlen", "gjt[fk", "gjt[fkf",
        "gjt[fkb", "[jntk", "[jntkf", "[jntkb", "vjue", "vj;tim", "vj;tv", "vj;tnt",
        "cvjukf", "cvjukb", "pyftv", "pyftnt", "pyf.n", "pyfk", "pyfkf", "pyfkb",
        "epyf.", "epyftim", "epyftn", "epyfk", "epyfkf", "epyfkb", "levftv", "levftnt",
        "levf.n", "levfk", "levfkf", "levfkb", "gjlevf.", "gjlevftim", "gjlevftn", "gjybvf.",
        "gjybvftn", "gjybvftv", "gjybvftnt", "gjybvf.n", "gjyzk", "gjyzkf", "gjyzkb", "db;e",
        "dblbn", "dblbv", "dblbnt", "dblzn", "dbltk", "dbltkf", "dbltkb", "edb;e",
        "edblbim", "edblbn", "edblbv", "edblbnt", "edblzn", "cksie", "cksibn", "cksibv",
        "cksibnt", "cksifn", "cksifk", "cksifkf", "cksifkb", "ecksie", "ecksibim", "ecksibn",
        "k.,k.", "k.,bn", "k.,bv", "k.,bnt", "k.,zn", "k.,bk", "k.,bkf", "k.,bkb",
        "ltkftv", "ltkftnt", "ltkf.n", "cltkfk", "cltkfkf", "cltkfkb", "cltkf.", "cltkftim",
        "cltkftn", "cltkftv", "cltkftnt", "cltkf.n", "hf,jnf.", "hf,jnftn", "hf,jnftv", "hf,jnftnt",
        "hf,jnf.n", "hf,jnfk", "hf,jnfkf", "hf,jnfkb", "buhf.", "buhftim", "buhftn", "buhftv",
        "buhftnt", "buhf.n", "buhfk", "buhfkf", "buhfkb", "gjbuhf.", "gjbuhftim", "gjbuhftn",
        "cb;e", "cblbim", "cblbn", "cblbv", "cblbnt", "cblzn", "cbltk", "cbltkf",
        "cbltkb", "cnj.", "cnjbim", "cnjbn", "cnjbv", "cnjbnt", "cnjzn", "cnjzk",
        "cnjzkf", "cnjzkb", "kt;e", "kt;bim", "kt;bn", "kt;bv", "kt;bnt", "kt;fn",
        "kt;fk", "kt;fkf", "kt;fkb", "cgk.", "cgbim", "cgbn", "cgbv", "cgbnt",
        "cgzn", "cgfk", "cgfkf", "cgfkb", "gjcgk.", "gjcgbim", "gjcgbn", "tkb",
        "gm.", "gm`im", "gm`n", "gm`v", "gm`nt", "gm.n", "gbk", "gbkb",
        "ujdjhbim", "ujdjhbv", "ujdjhbnt", "ujdjhzn", "ujdjhbk", "ujdjhbkf", "ujdjhbkb", "crf;tim",
        "crf;tn", "crf;tv", "crf;tnt", "crf;en", "crfpfk", "crfpfkf", "crfpfkb", "cghjie",
        "cghjcbim", "cghjcbn", "cghjcbv", "cghjcbnt", "cghjczn", "cghjcbk", "cghjcbkf", "cghjcbkb",
        "cghfibdf.", "cghfibdftim", "cghfibdftn", "jndtnbim", "jndtnbn", "jndtnbv", "jndtnbnt", "jndtnzn",
        "jndtnbk", "jndtnbkf", "jndtnbkb", "jndtxf.", "jndtxftim", "jndtxftn", "gjvjue", "gjvj;tim",
        "gjvj;tn", "gjvj;tv", "gjvj;tnt", "gjvjuen", "gjvjukf", "gjvjukb", "gjvjuf.", "gjvjuftim",
        "gjvjuftn", "regk.", "regbim", "regbn", "regbv", "regbnt", "regzn", "regbk",
        "regbkf", "regbkb", "gjregf.", "gjregftim", "gjregftn", "ghjlfv", "ghjlfim", "ghjlfcn",
        "ghjlflbv", "ghjlflbnt", "ghjlflen", "ghjlfk", "ghjlfkf", "ghjlfkb", "jnghfdk.", "jnghfdbim",
        "jnghfdbn", "jnghfdbv", "jnghfdbnt", "jnghfdzn", "jnghfdbk", "jnghfdbkf", "jnghfdbkb", "jnghfdkz.",
        "jnghfdkztim", "jnghfdkztn", "gjkexf.", "gjkexftim", "gjkexftn", "gjkexftv", "gjkexftnt", "gjkexf.n",
        "gjkexbk", "gjkexbkf", "gjkexbkb", "gjkexe", "gjkexbim", "gjkexbn", "pf,sdf.", "pf,sdftn",
        "pf,sdftv", "pf,sdftnt", "pf,sdf.n", "pf,sk", "pf,skf", "pf,skb", "pf,ele", "pf,eltim",
        "pf,eltn", "gjvy.", "gjvybn", "gjvybv", "gjvybnt", "gjvyzn", "gjvybk", "gjvybkf",
        "gjvybkb", "dth.", "dthbn", "dthbv", "dthbnt", "dthzn", "dthbk", "dthbkf",
        "dthbkb", "gjdth.", "gjdthbim", "gjdthbn", "yflt.cm", "yflttimcz", "yflttncz", "yflttvcz",
        "yflttntcm", "yflt.ncz", "yfltzkcz", "yfltzkfcm", "yfltzkbcm", ",j.cm", ",jbncz", ",jbvcz",
        ",jbntcm", ",jzncz", ",jzkcz", ",jzkfcm", ",jzkbcm", "cvt.cm", "cvt`ncz", "cvt`vcz",
        "cvt`ntcm", "cvt.ncz", "cvtzkcz", "cvtzkfcm", "cvtzkbcm", "eks,f.cm", "eks,ftncz", "eks,ftvcz",
        "eks,ftntcm", "eks,f.ncz", "cnfhf.cm", "cnfhftncz", "cnfhftvcz", "cnfhftntcm", "cnfhf.ncz", "cnfhfkcz",
        "cnfhfkfcm", "cnfhfkbcm", "gjcnfhf.cm", "gjcnfhftimcz", "gjcnfhftncz", "gsnf.cm", "gsnftncz", "gsnftvcz",
        "gsnftntcm", "gsnf.ncz", "gsnfkcz", "gsnfkfcm", "gsnfkbcm", "cj,bhf.cm", "cj,bhftncz", "cj,bhftvcz",
        "cj,bhftntcm", "cj,bhf.ncz", "cj,hfkcz", "cj,hfkfcm", "cj,hfkbcm", "cj,thecm", "cj,th`imcz", "cj,th`ncz",
        "execm", "exbncz", "exbvcz", "exbntcm", "exfncz", "exbkcz", "exbkfcm", "exbkbcm",
        "yfexecm", "yfexbimcz", "yfexbncz", "ujnjds", "ujnjdf", "ujnjdj", "ye;ty", "ye;yf",
        "ye;ys", "yflj,yj", "ljvf", "cbkmyj", "ckf,j", "ytvfkj", "rf;lst", "k.,fz",
        "k.,jt", "k.,st", "vyj.", "[jhjitt", "[jhjibt", "gkj[jt", "gkj[bt", ",jkmijt",
        ",jkmibt", "vfktymrjt", "vfktymrbt", "yjdst", "cnfhjt", "cnfhst", "vjkjlfz", "vjkjljt",
        "vjkjlst", "gthdjt", "gthdst", "dnjhjt", "dnjhst", "nhtnmt", "nhtnmb", "gjcktlytt",
        "gjcktlybt", "cktle.ott", "cktle.obt", "gjlheub", "ve;xbys", ";tyobys", "vfvs", "gfgs",
        "rdfhnbhs", "rjvyfns", "re[yb", "dfyyst", "nefktns", "cgfkmyb", "rjhbljhs", "ujhjlf",
        "ekbws", "ljhjub", "vfibys", "fdnj,ecs", "gjtplf", "cfvjk`ns", "vfufpbys", "irjks",
        "eybdthcbntns", "hf,jns", "jabcs", "ntktajys", "rjvgm.nths", "yjen,erb", "gkfyitns", "yfeiybrb",
        "rkfdbfnehs", "vsirb", "vjybnjhs", "'rhfys", "he,kb", "ljkkfhs", "wtys", "crblrb",
        "pfrfps", "ljcnfdrb", "lyz", "lyb", "ytltkb", "vtczws", "ujlf", "xfcf",
        "xfcs", "vbyens", "ctreyls", "enhf", "dtxthf", "yjxb", "gjujls", "lj;lz",
        "cytuf", "cjkywf", "yt,f", "j,kfrf", "nexb", "uhjps", "tls", "[kt,f",
        "cshf", "vzcf", "hs,s", "cegf", "cfkfns", "gbwws", ",ehuth", ",ehuths",
        "xfz", "xfb", "cjrb", "djls", "gbdf", "bpdbybnt", "ghjcnbnt", "cdblfybz",
        "gjplhfdktybz", "hj;ltybz", "lfdfqnt", "ytf", "tcntcndtyyj", ",tpeckjdyj", "dthjznyj", "rf;tncz",
        "nbgf", "j,otv", "ghjxbv", "ujdjhz", "xtcnyj", "ghbrjks", ";tcnb", "rhby;",
        "rhby;f", "dfq,", "dfq,f", "[fqg", "[fqgf", "vtv", "vtvs", "hjak",
        "hjakf", "kjk", "rtr", ",hfnfys", ",hfnbirb", "ctcnh`yrb", "ht,zn", "yfhjlf",
        "xtge[b", ",htlf", "rfqaf", "rfqajdj", "rhenfz", "cegthcrbq", "jnkbxyfz", "yjhvfkmyfz",
        "yjhvfkmyst", "gjyznyfz", "zcyfz", "j[etyyfz", "t,fyenfz", "ljk,j`,s", "velbks", "ujdy.rb",
        "lthmvf", "`krb", ",kbys", ",kbyxbrb", "x`", "ybx`", "ybx`ct", "ofcnz",
        "fufcm", "euecm", "ytfcm", "cgc", "g;", "gkbp", "cjhhb", "uje",
        "yjhv", "yjhvjc", "rcn", "rhx", "v,", "[p", ";bpf", ";bps",
        "bv,f", "bv,s", "jhe", "f[f[", "f[f[f", "[f[f", "[f[f[f", "gjyznytymrj",
        "jnkbxytymrj", ",scnhtt", ",scnhtq", "crjhtq", "crjhtt", "gjujlb", "gjujlbnt", "cnjq",
        "cnjqnt", "ckeifqnt", "cvjnhbnt", "ukzym", "ukzymnt",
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
        "рфтвощи",
        // contractions and slang the dictionary does not carry (35 more, 2026-12-12;
        // every typed form checked against the Russian dictionary — none is a Russian word)
        "вудшмукшуы", "куьуьиукы", "дьфщ", "здя", "ыкн", "тщщиы", "ппцз", "пдра",
        "вщте", "шыте", "фкуте", "вшвте", "сщгдвте", "цщгдвте", "ырщгдвте", "рфмуте",
        "рфыте", "рфвте", "нщгку", "ерунку", "шму", "цуму", "ерунму", "нщгдд",
        "ерундд", "нщгв", "рув", "ерунв", "фште", "црфесрф", "зкщддн", "зкщидн",
        "вуащ", "гтащкегтфеудн", "шь",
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
        // "руку" reported 2026-12-15: the inflected forms are missing from
        // the Russian dictionary bases while their other-layout readings
        // are English words — "руку" -> "here" and "руки" -> "herb" really
        // converted. The rest of the рука/ручка paradigm is listed as a
        // guard so a dictionary update cannot start converting it; the
        // reverse readings stay English ("here"/"herb" are dictionary
        // words typed correctly, never "руку"/"руки" mistyped).
        "рука", "руки", "руке", "руку", "рукой", "рукою", "рукам", "руками", "руках",
        "ручка", "ручки", "ручке", "ручку", "ручкой", "ручкою", "ручек",
        "ручкам", "ручками", "ручках",
        // Russian: platforms, tech and gaming abbreviations
        "пк", "тг", "тгк", "вк", "дс", "тт", "ии", "впн", "днс", "пдф", "фпс",
        "ещё", "еще", "нфт", "смм", "сео", "айти", "пиар", "эйчар", "кпи", "црм", "сдк",
        "апи", "урл", "хтмл", "жсон", "ип", "гпт", "нейро", "промпт",
        "бтс", "этх", "солана", "крипта", "токен", "стейкинг", "майнинг",
        "ютуб", "тикток", "инста", "дискорд", "стим", "твич", "реддит",
        "гитхаб", "докер", "линукс", "винда", "макос", "андроид", "айфон",
        "фронт", "бэк", "фулстек", "девопс", "qa", "юай", "юикс", "мвп",
        "стартап", "питч", "дедлайн", "таск", "баг", "фича", "релиз",
        "апдейт", "даунгрейд", "бэкап", "хостинг", "домен", "сервер",
        "юсб", "ссд", "озу", "цп", "хп", "мп", "лвл", "кд",
        "спб", "мск", "екб", "нск", "рф", "сша", "оон", "ук", "гр", "др",
        "тк", "тд", "тп", "см", "рис", "табл", "стр", "гл", "ст",
        // Russian: chat slang and shortenings
        "гг", "ггвп", "лол", "кек", "имхо", "рофл", "лмао", "кринж", "вайб",
        "хайп", "мем", "нуб", "афк", "омг", "изи", "спс", "пж", "хз", "мб",
        "кст", "крч", "норм", "плиз", "сорри", "го", "чо", "ага", "угу",
        "лан", "пон", "жиза", "имба", "ору", "ахах",
        // Russian: short function/question words and gaming slang the
        // dictionary bases do not carry ("почему"/"кик" reported 2026-12-13;
        // the whole class swept: every form below is missing from the typed
        // dictionary, so only the plausibility check stood between it and a
        // false conversion — "лут" -> "ken" and "дд" -> "ll" really did
        // convert). The reverse readings stay convertible: "gjxtve" is
        // still "почему" and "rbr" is still "кик" typed in the wrong layout.
        "почему", "какая", "какое", "какие", "такая", "такое", "такие",
        "нужно", "должен", "должна", "должны", "будет", "будут",
        "был", "была", "было", "были",
        "кик", "бан", "мут", "варн", "репорт", "чит", "читер", "лаги",
        "скилл", "скил", "тим", "тима", "сквад", "катка", "катку",
        "респаун", "спавн", "лут", "крафт", "гринд", "фарм", "бафф",
        "дебафф", "нерф", "страта", "раш", "кемп", "снейп", "хедшот",
        "килл", "дамаг", "хил", "хилер", "дд", "саппорт", "керри",
        "лайн", "ганк", "вард", "ульт", "ульта", "кулдаун", "вп",
        "ранкед", "баттл", "дроп", "трейд", "скам", "донат", "премиум", "вип",
        // English: platforms, tech and gaming abbreviations
        "pc", "tg", "vk", "ai", "vpn", "dns", "pdf", "fps", "usb", "ssd",
        "cpu", "gpu", "ram", "ip", "qr", "dm", "vc",
        "uk", "us", "eu", "un", "tv", "os", "ui", "ux", "am", "pm", "id",
        "sql", "api", "url", "html", "css", "json", "xml", "sdk", "ios",
        "mac", "win", "exe", "dll", "zip", "jpg", "png", "gif",
        // keyboard key names, written as-is in both layouts ("ctrl" is not "секд")
        "ctrl", "alt", "shift", "esc", "tab", "del", "enter",
        "секд", "сеак", "фде", "ыршае", "уыс", "ефи", "вуз", "утеук", "цшт",
        "http", "https", "www", "com", "net", "org",
        "tot", "nft", "smm", "seo", "pr", "hr", "kpi", "crm", "erp", "gpt", "prompt",
        "btc", "eth", "sol", "crypto", "token", "staking", "mining",
        "youtube", "tiktok", "insta", "discord", "steam", "twitch", "reddit",
        "github", "docker", "linux", "macos", "android", "iphone",
        "frontend", "backend", "fullstack", "devops", "mvp", "startup",
        "pitch", "deadline", "task", "bug", "feature", "release",
        "update", "backup", "hosting", "domain", "server",
        // English: chat slang and shortenings
        "gg", "ggwp", "glhf", "lol", "kek", "imho", "rofl", "lmao", "cringe",
        "meme", "vibe", "hype", "noob", "bro", "pls", "plz", "thx", "sry",
        "btw", "fyi", "idk", "omg", "wtf", "tbh", "afk", "ez", "ok", "hi", "yo",
        // English gaming terms the dictionary does not carry; "ult" is also
        // "где" in the wrong layout, but as a gaming term it wins here
        "lvl", "gank", "ult",
        // Internet/chat slang sweep (reported: "ок", "оке" 2026-12-13, then
        // "check the whole internet for such words"): ~1500 chat forms in
        // both layouts run through the dictionaries and the plausibility
        // check; below are the ones the dictionary bases do not carry, so
        // only the plausibility check stood guard. Several really did
        // false-convert before: "кк" -> "rr", "мгм", "сек" -> "ctr",
        // "лс", "дз", "зп", "рпг", "brb", "gtg", "fml", "tldr", "frfr".
        // Reverse readings stay convertible ("jrt" is still "оке" typed
        // in the wrong layout).
        // подтверждения/реакции
        "оке", "окей", "окэ", "окэй", "окс", "кк", "мгм", "дада", "нетнет", "ладно", "поняла",
        "понял", "понятн", "ясно", "понятно", "конечно", "конеш", "точно", "верно", "серьёзно",
        "серьезно", "реально", "прикольно", "прик", "круто", "здорово", "отлично", "прекрасно",
        "замечательно", "вау", "грустно", "нормально", "ништяк", "чётко", "четко", "годно",
        "согласен", "согласна", "спорно", "сомнительно", "врядли", "просто", "неа", "лады",
        "договорились", "пойдёт", "пойдет", "сойдёт", "сойдет", "годится", "подходит",
        "устраивает", "принято", "хватит", "довольно", "достаточно", "okey", "okie", "kk", "sus",
        "nocap", "frfr", "ngl", "ong", "lowkey", "highkey", "pog", "poggers", "lel", "brb", "gtg",
        "ttyl", "yw", "ikr", "idc", "idgaf", "fml", "smh", "icl", "iykyk", "wyd", "hbu", "wbu",
        "lmk", "hmu", "tysm", "srry", "omw", "otw", "irl", "istg", "iirc", "tldr",
        // приветствия/прощания
        "прив", "приветствую", "здравствуй", "здравствуйте", "здрасте", "здрасьте", "здарова",
        "здаров", "хай", "хеллоу", "доброй", "спокойной", "споки", "спокиноки", "покапока", "пок",
        "бывай", "удачи", "поздравляю", "поздравления", "сднём", "сднем", "байбай", "доскорого",
        "увидимся", "созвонимся", "спишемся", "держись", "крепись", "выздоравливай", "приятного",
        "аппетита", "cya", "laters", "gn", "gl", "hfgl",
        // благодарность/извинения
        "спасиб", "пасиб", "пасиба", "благодарю", "пож", "пжлст", "плз", "извини", "извините",
        "прости", "простите", "ссорри", "извиняюсь", "виноват", "виновата", "неловко", "стыдно",
        "нзч", "незачто", "обращайся", "помогу", "выручу",
        // смех/эмоции
        "хаха", "ахаха", "хах", "хехе", "хихи", "гы", "гыгы", "смеюсь", "люблю", "обожаю",
        "скучаю", "жду", "хд", "xd", "ппц", "пипец", "капец", "трындец", "бесит", "злюсь",
        "радуюсь", "счастлив", "счастлива", "грущу", "тоскую", "переживаю", "волнуюсь", "боюсь",
        "страшно", "жутко", "крипово", "стремно", "стрёмно", "фейспалм", "рукалицо", "ёлки",
        "елки", "ёмаё", "емае", "божечки", "мамочки", "пап", "haha", "hehe", "bruh", "yay", "yayy",
        // сокращения фраз
        "пч", "поэтом", "общем", "вобщем", "принципе", "впринципе", "нсд", "посути", "витоге",
        "кста", "щас", "сек", "секундочку", "минутку", "моментик", "подождите", "стой", "стойте",
        "погоди", "погодите", "слушай", "слушайте", "смотри", "смотрите", "глянь", "гляньте",
        "представь", "представьте", "прикинь", "прикиньте", "знаешь", "понимаешь", "видишь",
        "слышишь",
        // интернет/соцсети
        "инет", "офлайн", "акк", "ава", "аватарка", "никнейм", "лайк", "лайки", "дизлайк",
        "репост", "репосты", "коммент", "сторис", "рилс", "видос", "мемчик", "мемчики", "тренд",
        "хайповый", "флекс", "флексить", "кринжовый", "рофлить", "троллинг", "троллить", "хейт",
        "хейтер", "фан", "фэндом", "фандом", "шиппер", "хэдканон", "стрим", "чатик", "личка",
        "личку", "лс", "скрин", "скриншот", "гифка", "стикер", "эмодзи", "смайлик", "acc",
        "repost", "headcanon", "dms",
        // игры
        "тиммейт", "тиммейты", "нубы", "нубас", "скиллы", "лутать", "залутать", "крафтить",
        "гриндить", "фармить", "имбовый", "метовый", "рашить", "кемпить", "кемпер", "снейпить",
        "фраг", "спавниться", "респавниться", "ливнуть", "ливнул", "ливнула", "апнуть", "апнул",
        "апнула", "буст", "бустить", "гайд", "билд", "перк", "абилка", "ачивка", "квест", "данж",
        "моб", "нпс", "пвп", "пве", "рпг", "мморпг", "шутер", "батлрояль", "debuff", "strat",
        "headshot", "cooldown", "respawn", "npc", "pvp", "pve", "rpg", "mmorpg",
        // школа/работа
        "универ", "домашка", "домашку", "дз", "контрольная", "контрольную", "препод",
        "одногруппник", "созвон", "зп", "больничного", "выхи",
        // мемные/разговорные
        "дедка", "зая", "кисуля", "лапуля", "умничка", "лузер", "позорник", "bestie", "besties",
        "homie", "homies", "fam", "yall",
        // время/частота/степень
        "часто", "редко", "обычно", "возможно", "может", "можетбыть", "классно",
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

    // Built-in dictionaries of correct words: ~899k Russian forms (full
    // paradigms, expanded forms capped at 11 letters) and ~88k English
    // (Hunspell word lists, see THIRD-PARTY-NOTICES.md and
    // tools/build-layout-dictionary.py), front-coded and gzipped into an
    // embedded resource (~0.8 MB). Loaded once, lazily, on the first word
    // check; if anything goes wrong the lists stay empty and the
    // common-word lists plus the plausibility check still work.
    //
    // The words are NOT unpacked into ~987k strings (that would be tens of
    // MB of RAM for a word check that runs once per typed word). The
    // decompressed front-coded bytes stay as they are (~5.1 MB for both
    // languages) with a sparse index: every 128th word decoded, so a
    // lookup binary-searches the index and then decodes at most 128
    // entries. Same answers, far less memory.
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
            // presized: growing by doubling would copy the ~5.1 MB several times
            // and leave the freed pages in the working set
            using var buffer = new MemoryStream(5_200_000);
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
            // (~987k of them) churned the GC heap at warmup and the touched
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
    internal static int Penalty(string word, bool english, bool isTyped = false)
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
        if (english && isTyped)
            // Layout punctuation inside a word ("yf[eq", "t,fnm", "ik.[f") is
            // Russian typed in the English layout: х/б/ю/ж/э/ё/ъ sit on the
            // [ , . ; ' ` ] keys, and real English words never contain them.
            // Without this, such words scored 0 and never converted unless
            // the dictionary knew them. Contractions ("don't") stay safe:
            // their Russian reading scores far worse than the +4.
            foreach (char c in word)
                if (c is '[' or ']' or ';' or ',' or '.' or '`') penalty += 4;   // not '\'': can't/don't are English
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
        // Code, versions and laughter are not layout mistakes: a digit inside
        // ("win11", "mp3") or one letter repeated ("aaa", "ххх") stays as typed.
        if (typed.Any(char.IsDigit)) return false;
        if (typed.Length >= 3 && typed.All(c => c == typed[0])) return false;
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
        int typedPenalty = Penalty(typed, typedEnglish, isTyped: true);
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

    /// <summary>Is this key producing an upper-case letter? CapsLock only
    /// affects letter keys, and Shift cancels it there (Shift+CapsLock types
    /// lower case) — the old "shift OR caps" recorded such letters as upper
    /// and the conversion retyped the word in caps the user never typed.
    /// Layout-punctuation keys ([ ] ; ' , . `) ignore CapsLock entirely.</summary>
    internal static bool IsUpperKey(int vk, bool shift, bool caps) =>
        vk is >= 'A' and <= 'Z' ? shift ^ caps : shift;

    /// <summary>camelCase, iPhone, McDonald, YouTube: an upper-case letter
    /// after the first, without the whole word being upper case, is a name or
    /// code — never a layout mistake.</summary>
    internal static bool HasMixedCase(string typed)
    {
        bool anyUpper = typed.Any(char.IsUpper);
        bool anyLower = typed.Any(char.IsLower);
        return anyUpper && anyLower && typed.Skip(1).Any(char.IsUpper);
    }

    /// <summary>ALL-CAPS words are acronyms until proven otherwise: they only
    /// convert when the other reading is a known word ("GHBDTN" = ПРИВЕТ),
    /// never on plausibility alone ("NASA", "JSON" stay).</summary>
    internal static bool IsAllCaps(string typed) =>
        typed.Any(char.IsLetter) && !typed.Any(char.IsLower);

    /// <summary>A boundary that means code/URL/email, not a sentence:
    /// "user@gmail", "a/b", "x=1", "abc123". The word before it — and the one
    /// right after it — is left alone.</summary>
    internal static bool IsCodeBoundary(char boundary) =>
        boundary != '\0' && (char.IsDigit(boundary)
            || "@\\/_#=$%~^&*+<>|".Contains(boundary));

    /// <summary>ShouldConvert with the case the user actually typed.</summary>
    internal static bool ShouldConvertTyped(string typedOriginal, string candidate, bool typedEnglish)
    {
        if (HasMixedCase(typedOriginal)) return false;
        string typed = typedOriginal.ToLowerInvariant();
        if (IsAllCaps(typedOriginal))
            return IsKnownMistyping(typed, candidate, typedEnglish);
        return ShouldConvert(typed, candidate, typedEnglish);
    }

    // ------------------------------------------------------------------ T9 text fixing

    // Slang and strong language the dictionaries do not carry: T9 must never
    // "fix" these into polite dictionary words. Same everyday forms the
    // layout lists above know, on the candidate side.
    private static readonly HashSet<string> T9Protected = new(
        ("бля блять блядь блядский блядство нахуй похуй хуй хуя хуйня хуйню хуйни хуйло хуёвый хуево хуёво охуеть охуел охуела охуели охуенно охуенный нахуя дохуя нихуя пизда пиздец пиздатый пиздато пиздёж пиздеть пиздит пиздишь пиздюк распиздяй опизденеть ебать ебаный ёбаный ебанутый ёбнутый ебанат ебало ебал ебёт ебут ебашить заебать заебал заебала заебись доебаться отъебись уебать уебок уёбок разъебать съебаться проебать выебать поебать наебать подъебать ебаться ебучий ёбля ёпта ёбнуться долбоёб сука суки суку сучка сучки сучонок сучара мудак мудаки мудила мудень говно говнюк дерьмо залупа манда пидор пидорас педик гандон гондон шлюха шлюхи шлюху шлюшка хер херня херню нахер похер хрен хрень нахрен фигня фигню нафиг пофиг дофига нифига офигеть офигел офигенно офигенный капец трындец скотина тварь мразь урод ублюдок сволочь падла гнида козёл козел жопа жопы жопу жопой задница задницу срать засранец сраный сраная срач обосраться посрать насрать ссать ссыкун блевать дрочить дрочер трахать трахаться дурак дура дурочка дебил идиот кретин тупой тупая лох чмо отстой лажа фуфло шваль дрянь гадость гад гадина зараза чёрт черт чо ваще блин жесть прикол прикольно круто классно супер отлично замечательно прекрасно здорово нормально понятно ясно видно слышно можно нельзя надо нужно жалко обидно страшно весело грустно скучно интересно важно сложно легко трудно быстро медленно далеко близко высоко низко широко узко глубоко какая какое какие такая такое такие другая другое другие каждая каждое которые которая которое старая маленькая плохая хорошая большая новая первая вторая третья последняя следующая главная важная нужная разная здравствуйте извини прости девчонка девчонки пацан пацаны чувак чуваки братан братишка сестрёнка дружище кореш приятель девушка девушки ребята народ штука ерунда чепуха чушь бред хочешь будешь делаешь знаешь понимаешь видишь слышишь думаешь любишь ждёшь идёшь едешь живёшь работаешь учишься стараешься пытаешься собираешься боишься смеёшься улыбаешься удивляешься скучаешь веришь помнишь забываешь представляешь чувствуешь замечаешь").Split(' '));

    internal static bool IsT9Protected(string word) =>
        T9Protected.Contains(word) || IsNeverConvert(word);

    // Everyday words in their correct form, derived from the common
    // mistyping lists above (TypedInEnglish read in Russian, TypedInRussian
    // read in English). Only FindTypoCorrection uses them, to break ties
    // between correction candidates, so they are built lazily on the first
    // ambiguous typo rather than at class load.
    private static readonly Lazy<(HashSet<string> Ru, HashSet<string> En)> CommonWords =
        new(BuildCommonWords);

    private static (HashSet<string> Ru, HashSet<string> En) BuildCommonWords()
    {
        var enToRu = new Dictionary<char, char>();
        var ruToEn = new Dictionary<char, char>();
        foreach (var (en, ru) in LetterKeys.Values)
        {
            enToRu[en] = ru;
            ruToEn[ru] = en;
        }
        HashSet<string> Convert(IEnumerable<string> words, Dictionary<char, char> map) =>
            words.Select(w => new string(
                w.Select(c => map.TryGetValue(c, out var mapped) ? mapped : c).ToArray()))
                .ToHashSet();
        return (Convert(TypedInEnglish, enToRu), Convert(TypedInRussian, ruToEn));
    }

    /// <summary>
    /// The one obvious correction for a typo, or null. Deliberately cautious:
    /// only a transposed pair, a missing letter or an extra letter. Letter
    /// replacement is not offered — a valid form the dictionary lacks is one
    /// replacement away from a different real word and must not be "fixed"
    /// into it. When several dictionary words are that close, the everyday
    /// one wins if exactly one candidate is a common word: since the
    /// dictionary grew full Russian paradigms (~899k forms), obscure
    /// inflected forms compete with the obvious correction ("привте" is one
    /// edit from both "привет" and "прите", "привеет" from "привет" and
    /// "привете"), and giving up on every ambiguity would stop fixing the
    /// most common typos. A tie with no common word, or with two, is still
    /// left alone ("adress" could be "dress" or "address").
    /// </summary>
    internal static string? FindTypoCorrection(string word, bool english)
    {
        if (word.Length < 4 || IsT9Protected(word) || IsKnownWord(word, english)) return null;
        string alphabet = english ? "abcdefghijklmnopqrstuvwxyz" : "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
        var candidates = new HashSet<string>();
        void Consider(string variant)
        {
            if (variant != word && IsKnownWord(variant, english)) candidates.Add(variant);
        }
        for (int i = 0; i + 1 < word.Length; i++)   // transposed neighbours: "привте" -> "привет"
            Consider(word[..i] + word[i + 1] + word[i] + word[(i + 2)..]);
        for (int i = 0; i < word.Length; i++)       // an extra letter: "привеет" -> "привет"
            Consider(word[..i] + word[(i + 1)..]);
        for (int i = 0; i <= word.Length; i++)      // a missing letter: "компютер" -> "компьютер"
            foreach (char c in alphabet)
                Consider(word[..i] + c + word[i..]);
        if (candidates.Count <= 1) return candidates.FirstOrDefault();
        var common = english ? CommonWords.Value.En : CommonWords.Value.Ru;
        var everyday = candidates.Where(common.Contains).ToList();
        return everyday.Count == 1 ? everyday[0] : null;
    }

    /// <summary>Apply the typed word's case pattern to its correction (first letter).</summary>
    internal static string MatchCase(string typed, string correction) =>
        typed.Length > 0 && char.IsUpper(typed[0]) && correction.Length > 0
            ? char.ToUpperInvariant(correction[0]) + correction[1..]
            : correction;

    // ------------------------------------------------------------------ smart-input notices & undo

    /// <summary>One fix the island just made (original → fixed), for the hint pill.</summary>
    public sealed record Correction(string Original, string Fixed);

    /// <summary>Raised on the hook thread after a layout/typo fix; the island shows the hint pill.</summary>
    public static event Action<Correction>? CorrectionNotice;

    private sealed record LastFix(IntPtr Window, IntPtr Focus, string Before, string After,
                                  bool? SwitchBackToRussian, DateTime At);
    private static LastFix? _lastFix;
    private const int VK_PAUSE = 0x13;

    /// <summary>Terminals: commands and code are never "fixed" (class, not one app).</summary>
    private static readonly HashSet<string> TerminalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "cmd", "powershell", "pwsh", "conhost", "mintty", "wezterm-gui",
        "alacritty", "kitty", "ConEmu64", "ConEmu", "Tabby", "Hyper", "putty", "OpenConsole",
    };

    internal static bool IsTerminalProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        string name = processName.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return TerminalProcesses.Contains(name);
    }

    /// <summary>«привет , как» → «привет, как»: only after a letter, never after a digit (decimals).</summary>
    internal static bool ShouldTidySpaceBeforePunctuation(char punctuation, bool lastWasSpace, bool lastWasLetter) =>
        lastWasSpace && lastWasLetter && punctuation is ',' or ';' or ':' or '.' or '!' or '?';

    private static uint _namePid;
    private static string _nameCache = "";
    private static string ProcessNameOf(uint pid)
    {
        if (pid == _namePid) return _nameCache;
        _namePid = pid;
        try { using var p = Process.GetProcessById((int)pid); _nameCache = p.ProcessName; }
        catch { _nameCache = ""; }
        return _nameCache;
    }

    private static void RecordFix(IntPtr window, IntPtr focus, string before, string after,
                                  bool? switchBackToRussian, Settings settings)
    {
        _lastFix = new LastFix(window, focus, before, after, switchBackToRussian, DateTime.UtcNow);
        if (settings.SmartInputHints && before.TrimEnd() != after.TrimEnd())
        {
            try { CorrectionNotice?.Invoke(new Correction(before.TrimEnd(), after.TrimEnd())); }
            catch (Exception ex) { Log.Write("smart input hint: " + ex.GetType().Name); }
        }
    }

    /// <summary>
    /// Pause undoes the last fix: the fixed text (still right before the caret —
    /// any other keypress forgets the fix) is deleted and the original retyped,
    /// layout switched back when the fix had switched it.
    /// </summary>
    private static bool TryUndoLastFix(IntPtr window, IntPtr focus)
    {
        var fix = _lastFix;
        if (fix == null || fix.Window != window) return false;
        if (fix.Focus != IntPtr.Zero && focus != IntPtr.Zero && fix.Focus != focus) return false;
        if ((DateTime.UtcNow - fix.At).TotalSeconds > 60) { _lastFix = null; return false; }
        if (IsPasswordField(focus)) return false;
        _lastFix = null;
        var inputs = new List<INPUT>();
        for (int i = 0; i < fix.After.Length; i++) { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        SendScreenText(fix.Before);
        if (fix.SwitchBackToRussian is bool toRussian) SwitchLayout(window, toRussian);
        ResetTypingState();
        return true;
    }

    /// <summary>Type text as it was on screen (Enter/Tab as keys, the rest as unicode).</summary>
    private static void SendScreenText(string text)
    {
        var inputs = new List<INPUT>();
        foreach (char c in text)
        {
            int vk = c switch { '\n' => VK_RETURN, '\t' => VK_TAB, _ => 0 };
            if (vk != 0) { inputs.Add(Key(vk, false)); inputs.Add(Key(vk, true)); }
            else { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
        }
        if (inputs.Count > 0) SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private static string BoundaryText(int vk, char boundary) => vk switch
    {
        VK_SPACE => " ", VK_RETURN => "\n", VK_TAB => "\t",
        _ => boundary == '\0' ? "" : boundary.ToString(),
    };

    // ------------------------------------------------------------------ keyboard hook

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
    private const int WM_KEYUP = 0x0101, WM_SYSKEYUP = 0x0105;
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
    private static bool _capsKeyDown;   // autorepeat guard: holding CapsLock must toggle once, not per repeat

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
                _ = CommonWords.Value;   // T9 tie-break sets: same reason, not in the hook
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
        if (code < 0) return CallNextHookEx(_hook, code, wParam, lParam);
        var key = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
        if ((key.Flags & LLKHF_INJECTED) != 0)   // our own retyping: never react to it
            return CallNextHookEx(_hook, code, wParam, lParam);
        if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
        {
            if (key.VkCode == VK_CAPITAL) _capsKeyDown = false;
            return CallNextHookEx(_hook, code, wParam, lParam);
        }
        if (wParam != WM_KEYDOWN && wParam != WM_SYSKEYDOWN)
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

    // T9 sentence state, tracked beside the word buffer
    private static bool _sentenceStart;      // after . ! ? (or Enter): next letter is capitalised
    private static bool _lastWasSpace;
    private static char _lastPunctuation;    // , ; : ! ? right before the caret, '\0' when none
    private static bool _lastWasWordChar;    // a letter/digit right before the caret
    private static bool _lastWasLetter;      // a letter (not a digit) before the last space
    private static bool _afterCodeBoundary;  // word starts right after @ / _ = digit…: code, not text

    private static void ResetTypingState()
    {
        _word.Clear();
        _sentenceStart = false;
        _lastWasSpace = false;
        _lastPunctuation = '\0';
        _lastWasWordChar = false;
        _lastWasLetter = false;
        _afterCodeBoundary = false;
        LivePauseTimer.Change(Timeout.Infinite, Timeout.Infinite);
        lock (LiveLock) LiveSegment.Reset();
    }

    // -------------------------------------------------- real-time translator
    // While it is on, it owns the typed text sentence by sentence: the layout
    // switcher and T9 stand down, so they never fight it for the same text.
    // A sentence is finished by terminal punctuation + space, by a short pause
    // in typing, or when a chunk grows long without a full stop.
    private static readonly LiveTranslateSegment LiveSegment = new();
    private static readonly object LiveLock = new();
    private static readonly LiveTranslateCache LiveCache = new();
    private static readonly Queue<LiveTranslateJob> LiveQueue = new();
    private static bool _liveWorkerRunning;
    private static IntPtr _liveWindow, _liveFocus;
    private const int LivePauseMs = 1500;        // a pause this long finishes the sentence
    private const int LiveLongChunk = 180;       // a chunk this long is translated at the next space
    private static readonly System.Threading.Timer LivePauseTimer =
        new(_ => LivePauseElapsed(), null, Timeout.Infinite, Timeout.Infinite);

    /// <summary>The translator was switched off: pending replacements must not land.</summary>
    public static void ResetLiveTranslate()
    {
        LivePauseTimer.Change(Timeout.Infinite, Timeout.Infinite);
        lock (LiveLock) LiveSegment.Reset();
    }

    private static void RestartLivePause() =>
        LivePauseTimer.Change(LivePauseMs, Timeout.Infinite);

    /// <summary>The user paused: whatever sentence is on screen is finished and translates
    /// as a whole — this is also how a message without a full stop gets translated before
    /// Enter sends it. A lone short word is left alone until it grows or ends properly.</summary>
    private static void LivePauseElapsed()
    {
        var settings = Settings.Current;
        if (!settings.LiveTranslateEnabled) return;
        lock (LiveLock)
        {
            if (GetForegroundWindow() != _liveWindow) return;
            var chunk = LiveSegment.ChunkText.Trim();
            if (chunk.Length < 12 && !chunk.Contains(' ') && !LiveTranslate.EndsSentence(chunk)) return;
            TryCompleteLiveChunk(settings, LiveSegment.Length);
        }
    }

    /// <summary>Finish the current chunk (up to endExclusive) as one sentence job, or skip
    /// it when it is code/a URL/already in the target language. Caller holds LiveLock.</summary>
    private static void TryCompleteLiveChunk(Settings settings, int endExclusive)
    {
        string chunk = LiveSegment.ChunkText;
        int take = Math.Clamp(endExclusive - (LiveSegment.Length - chunk.Length), 0, chunk.Length);
        string sentence = chunk[..take].Trim();
        var (from, to) = LiveTranslate.EffectivePair(
            settings.LiveTranslateDirection, settings.LiveTranslateFrom, settings.LiveTranslateTo);
        var pair = LiveTranslate.WorthTranslatingSentence(sentence)
            ? LiveTranslate.ResolvePair(sentence, from, to)
            : null;
        if (pair == null) { LiveSegment.SkipChunk(endExclusive); return; }
        var job = LiveSegment.CompleteChunk(pair.Value.From, pair.Value.To, endExclusive);
        if (job != null) LiveEnqueue(job, _liveWindow, _liveFocus);
    }

    private static void LiveEnqueue(LiveTranslateJob job, IntPtr window, IntPtr focus)
    {
        lock (LiveLock)
        {
            _liveWindow = window;
            _liveFocus = focus;
            LiveQueue.Enqueue(job);
            if (_liveWorkerRunning) return;
            _liveWorkerRunning = true;
        }
        _ = Task.Run(LiveWorkerAsync);
    }

    /// <summary>
    /// Translates queued sentences one by one, in the order they were finished, and
    /// applies each replacement to the segment model. Anything typed meanwhile
    /// is retyped after the translation, so the order on screen never mixes.
    /// A network failure leaves the sentence exactly as typed, silently.
    /// </summary>
    private static async Task LiveWorkerAsync()
    {
        while (true)
        {
            LiveTranslateJob job;
            lock (LiveLock)
            {
                if (LiveQueue.Count == 0) { _liveWorkerRunning = false; return; }
                job = LiveQueue.Dequeue();
            }
            if (job.Cancelled) continue;
            string? translation = LiveCache.Get(job.From, job.To, job.Text, out bool knownMiss);
            if (translation == null && !knownMiss)
            {
                try
                {
                    var task = CaptureService.TranslatePairAsync(job.Text, job.From, job.To);
                    if (await Task.WhenAny(task, Task.Delay(6000)) == task)
                    {
                        translation = (await task).Trim();
                        if (translation.Length == 0) translation = null;
                    }
                }
                catch { translation = null; }
                if (translation != null) LiveCache.Put(job.From, job.To, job.Text, translation);
                else LiveCache.PutMiss(job.From, job.To, job.Text);
            }
            if (translation == null) continue;   // offline: the text stays as typed
            translation = LiveTranslate.MatchSentenceCase(job.Text, translation);
            // keep the sentence's closing punctuation if the endpoint dropped it
            if (job.Text.Length > 0 && job.Text[^1] is '.' or '!' or '?' or '…'
                && translation.Length > 0 && translation[^1] is not ('.' or '!' or '?' or '…'))
                translation += job.Text[^1];
            if (string.Equals(translation, job.Text, StringComparison.Ordinal)) continue;
            lock (LiveLock)
            {
                // the user may have clicked away while the network answered:
                // replacing text in another window would corrupt it
                if (GetForegroundWindow() != _liveWindow) { LiveSegment.Reset(); continue; }
                var edit = LiveSegment.Apply(job, translation);
                if (edit == null) continue;
                var inputs = new List<INPUT>();
                for (int i = 0; i < edit.Value.Backspaces; i++)
                { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
                foreach (var c in edit.Value.Retype)
                { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
                if (inputs.Count > 0)
                    SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
            }
        }
    }

    private static void SendText(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var c in text) { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
        if (inputs.Count > 0) SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// <summary>True when the key was swallowed because the word before it is being converted.</summary>
    private static bool HandleKey(int vk, uint scan)
    {
        if (vk == VK_CAPITAL)
        {
            // one toggle per physical press: autorepeat keydowns while the key
            // is held used to flip _caps back and forth, desyncing it from the
            // real CapsLock — after that every converted word came out in caps
            // (or lower case) the user never typed, as if the island had
            // switched CapsLock itself. The island never sends VK_CAPITAL.
            if (!_capsKeyDown) { _caps = !_caps; _capsKeyDown = true; }
            return false;
        }
        if (vk is VK_SHIFT or 0xA0 or 0xA1) return false;   // modifiers alone change nothing
        if (Down(VK_CONTROL) || Down(VK_MENU) || Down(VK_LWIN) || Down(VK_RWIN))
        {
            ResetTypingState();   // shortcuts are not typing
            return false;
        }
        if (vk == VK_BACK)
        {
            if (_word.Count > 0) _word.RemoveAt(_word.Count - 1);
            LivePauseTimer.Change(Timeout.Infinite, Timeout.Infinite);
            lock (LiveLock) LiveSegment.Backspace();
            _lastWasSpace = false;
            _lastPunctuation = '\0';
            return false;
        }
        if (vk is VK_ESCAPE or 0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2E)
        {
            ResetTypingState();   // navigation: the caret is somewhere else now
            return false;
        }

        var fg = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(fg, out uint pid);
        if (fg == IntPtr.Zero || pid == (uint)Environment.ProcessId)
        {
            ResetTypingState();   // never inside Lagoon itself
            return false;
        }
        if (vk == VK_PAUSE)
            return TryUndoLastFix(fg, FocusedControl(thread));   // Pause cancels the last fix
        _lastFix = null;   // any other key: the fixed text is no longer right before the caret
        if (IsTerminalProcess(ProcessNameOf(pid)))
        {
            ResetTypingState();   // terminals: commands are never "fixed"
            return false;
        }
        var focus = FocusedControl(thread);
        // clicked or tabbed into another field (a zero focus means "unknown", not "changed":
        // some programs report it intermittently and must not wipe the word being typed)
        if (fg != _wordWindow || (focus != IntPtr.Zero && _wordFocus != IntPtr.Zero && focus != _wordFocus))
        {
            ResetTypingState();
            _wordWindow = fg;
        }
        if (focus != IntPtr.Zero) _wordFocus = focus;

        int lang = (int)((long)GetKeyboardLayout(thread) & 0xFFFF) & 0x3FF;
        bool typedEnglish = lang == 0x09;          // English (any variant)
        bool pairLayout = typedEnglish || lang == 0x19;
        var settings = Settings.Current;
        bool live = settings.LiveTranslateEnabled && !IsPasswordField(focus);
        // Axel Keys fixing (and the hint on): its fixing owns the word, ours pauses
        // so nothing is changed twice. Since 3.1.0 the on/paused signal decides, so a
        // paused Axel Keys hands the word back to Lagoon at once.
        bool axelPaused = SupportedApps.OwnFixingPaused(settings.AxelHint, SupportedApps.AxelFixing());
        // the translator owns the text while it is on: T9 and the layout
        // switcher stand down instead of fighting it for the same sentences
        bool t9 = !live && !axelPaused && settings.T9Enabled && pairLayout && !IsPasswordField(focus);

        if (LetterKeys.TryGetValue(vk, out var letters))
        {
            bool upper = IsUpperKey(vk, Down(VK_SHIFT), _caps);
            if (t9 && _word.Count == 0 && pairLayout)
            {
                char typedChar = typedEnglish ? letters.En : letters.Ru;
                bool isLetter = char.IsLetter(typedChar);
                // "привет,как" -> "привет, как": a space after , ; : ! ?
                // (not after a dot: domains and decimals keep their shape)
                if (settings.T9Spaces && _lastPunctuation is ',' or ';' or ':' or '!' or '?' && isLetter)
                {
                    bool cap = settings.T9Capitalize && _sentenceStart && !upper;
                    _word.Add((vk, upper || cap));
                    _lastPunctuation = '\0';
                    _lastWasSpace = false;
                    _sentenceStart = false;
                    _lastWasWordChar = true;
                    SendText(" " + (upper || cap ? char.ToUpperInvariant(typedChar) : typedChar));
                    return true;
                }
                // capital letter at the start of a sentence
                if (settings.T9Capitalize && _sentenceStart && !upper && isLetter)
                {
                    _word.Add((vk, true));
                    _sentenceStart = false;
                    _lastWasSpace = false;
                    _lastPunctuation = '\0';
                    _lastWasWordChar = true;
                    SendText(char.ToUpperInvariant(typedChar).ToString());
                    return true;
                }
            }
            _word.Add((vk, upper));
            if (_word.Count > 64) _word.Clear();   // not a word any more
            if (live)
            {
                // the character as it lands on screen: mapped for RU/EN, asked from
                // Windows for any other layout the chosen languages may be typed in
                char typedChar = pairLayout
                    ? (upper ? char.ToUpperInvariant(typedEnglish ? letters.En : letters.Ru)
                             : typedEnglish ? letters.En : letters.Ru)
                    : BoundaryChar(vk, scan, thread);
                lock (LiveLock)
                {
                    _liveWindow = fg;
                    _liveFocus = focus;
                    if (typedChar == '\0') LiveSegment.Reset();
                    else
                    {
                        if (LiveSegment.Length > 2000 && !LiveSegment.HasPending) LiveSegment.Reset();
                        LiveSegment.Append(typedChar);
                    }
                }
                RestartLivePause();
            }
            _lastWasSpace = false;
            _lastPunctuation = '\0';
            _sentenceStart = false;
            _lastWasWordChar = true;
            _lastWasLetter = char.IsLetter(typedEnglish ? letters.En : letters.Ru);
            return false;
        }

        // anything else ends the word
        var word = _word.ToArray();
        _word.Clear();
        if (IsPasswordField(focus)) { ResetTypingState(); return false; }
        if (!pairLayout && !live) { ResetTypingState(); return false; }

        // T9: a second space in a row becomes ". " (like on a phone), or is
        // simply swallowed so spaces do not pile up
        if (vk == VK_SPACE && t9 && _lastWasSpace && word.Length == 0)
        {
            if (settings.T9DoubleSpacePeriod && _lastWasWordChar)
            {
                // text ends with "word ": turn it into "word. "
                var inputs = new List<INPUT> { Key(VK_BACK, false), Key(VK_BACK, true) };
                foreach (var c in ". ") { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
                SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
                _sentenceStart = true;
                _lastWasWordChar = false;
                return true;
            }
            if (settings.T9Spaces) return true;   // swallow the extra space
        }

        char boundary = vk is VK_SPACE or VK_RETURN or VK_TAB ? '\0' : BoundaryChar(vk, scan, thread);

        // «привет , как» → «привет, как» (same switch as the other spacing fixes)
        if (t9 && settings.T9Spaces && word.Length == 0
            && ShouldTidySpaceBeforePunctuation(boundary, _lastWasSpace, _lastWasLetter))
        {
            var inputs = new List<INPUT> { Key(VK_BACK, false), Key(VK_BACK, true),
                                           Unicode(boundary, false), Unicode(boundary, true) };
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
            RecordFix(fg, focus, " " + boundary, boundary.ToString(), switchBackToRussian: null, settings);
            _lastWasSpace = false;
            _lastWasLetter = false;
            _lastPunctuation = boundary is ',' or ';' or ':' ? boundary : '\0';
            _sentenceStart = boundary is '.' or '!' or '?';
            _lastWasWordChar = false;
            return true;
        }

        bool converted = false;
        bool codeContext = _afterCodeBoundary || IsCodeBoundary(boundary);

        if (live)
        {
            // Enter/Tab usually send the text or leave the field: pending
            // replacements must not land in whatever comes next. A sentence
            // without a full stop translates on the typing pause before Enter.
            if (vk is VK_RETURN or VK_TAB)
            {
                LivePauseTimer.Change(Timeout.Infinite, Timeout.Infinite);
                lock (LiveLock) LiveSegment.Reset();
            }
            else
            {
                char boundaryChar = vk == VK_SPACE ? ' ' : boundary;
                if (boundaryChar == '\0')
                {
                    // a key we cannot read as a character: the model no longer
                    // matches the screen, so nothing may be replaced
                    LivePauseTimer.Change(Timeout.Infinite, Timeout.Infinite);
                    lock (LiveLock) LiveSegment.Reset();
                }
                else
                {
                    lock (LiveLock)
                    {
                        _liveWindow = fg;
                        _liveFocus = focus;
                        LiveSegment.Append(boundaryChar);
                        // a finished sentence (". " / "! " / "? "), or a long chunk
                        // with no full stop, translates as one whole piece
                        if (boundaryChar == ' ')
                        {
                            var chunk = LiveSegment.ChunkText;
                            if (LiveTranslate.EndsSentence(chunk) || chunk.Trim().Length >= LiveLongChunk)
                                TryCompleteLiveChunk(settings, LiveSegment.Length - 1);
                        }
                    }
                    RestartLivePause();
                }
            }
            if (!pairLayout) return false;   // no layout switching/T9 outside the RU/EN pair
        }

        if (!live && !axelPaused && word.Length >= 2 && settings.AutoLayoutSwitch && !codeContext)
        {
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
                if (IsKnownMistyping(trimmedTyped, trimmedCandidate, typedEnglish)
                    && !IsKnownMistyping(typed, candidate, typedEnglish))
                {
                    take--;
                    typed = trimmedTyped;
                    candidate = trimmedCandidate;
                    known = true;
                }
            }
            string typedOriginal = WordText(word, typedEnglish, take);
            if ((known && !HasMixedCase(typedOriginal))
                || ShouldConvertTyped(typedOriginal, candidate, typedEnglish))
            {
                // convert: swallow the boundary key, delete the word, switch layout, retype it correctly
                string fixedWord = WordText(word, !typedEnglish, take);
                string tail = take < word.Length ? WordText(word, typedEnglish, word.Length)[take..] : "";
                SwitchLayout(fg, toRussian: typedEnglish);
                RetypeWord(word.Length, fixedWord + tail, vk, boundary);
                RecordFix(fg, focus, typedOriginal + tail + BoundaryText(vk, boundary),
                          fixedWord + tail + BoundaryText(vk, boundary),
                          switchBackToRussian: !typedEnglish, settings);
                converted = true;
            }
        }

        // T9 typo fixing, only when the layout switcher left the word alone
        if (!converted && t9 && settings.T9FixTypos && word.Length >= 4 && !codeContext)
        {
            string typedWord = WordText(word, typedEnglish, word.Length);
            string? correction = HasMixedCase(typedWord) ? null
                : FindTypoCorrection(typedWord.ToLowerInvariant(), typedEnglish);
            if (correction != null)
            {
                string fixedWord = MatchCase(typedWord, correction);
                RetypeWord(word.Length, fixedWord, vk, boundary);
                RecordFix(fg, focus, typedWord + BoundaryText(vk, boundary),
                          fixedWord + BoundaryText(vk, boundary), switchBackToRussian: null, settings);
                converted = true;
            }
        }

        // T9: a full stop at the end of a sentence when Enter is pressed
        if (!converted && t9 && settings.T9Period && vk == VK_RETURN && _lastWasWordChar)
        {
            var inputs = new List<INPUT>();
            foreach (var c in ".") { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
            inputs.Add(Key(VK_RETURN, false)); inputs.Add(Key(VK_RETURN, true));
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
            converted = true;
        }

        // sentence state for the next word
        if (vk == VK_SPACE)
        {
            _lastWasSpace = true;
            _lastPunctuation = '\0';
            // _lastWasLetter stays: it describes the word before this space
        }
        else if (vk == VK_RETURN)
        {
            _sentenceStart = true;
            _lastWasSpace = false;
            _lastPunctuation = '\0';
            _lastWasWordChar = false;
        }
        else if (boundary is '.' or '!' or '?')
        {
            _sentenceStart = true;
            _lastPunctuation = boundary;
            _lastWasSpace = false;
            _lastWasWordChar = false;
        }
        else if (boundary is ',' or ';' or ':')
        {
            _lastPunctuation = boundary;
            _lastWasSpace = false;
            _lastWasWordChar = false;
        }
        else
        {
            _lastWasSpace = false;
            _lastPunctuation = '\0';
            if (vk is >= '0' and <= '9') { _lastWasWordChar = true; _lastWasLetter = false; }
        }
        _afterCodeBoundary = IsCodeBoundary(boundary);
        return converted;
    }

    /// <summary>Delete the typed word, type its replacement, then the boundary key.</summary>
    private static void RetypeWord(int typedLength, string replacement, int boundaryVk, char boundary)
    {
        var inputs = new List<INPUT>();
        for (int i = 0; i < typedLength; i++) { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
        foreach (var c in replacement) { inputs.Add(Unicode(c, false)); inputs.Add(Unicode(c, true)); }
        if (boundaryVk is VK_SPACE or VK_RETURN or VK_TAB)
        {
            inputs.Add(Key(boundaryVk, false)); inputs.Add(Key(boundaryVk, true));
        }
        else if (boundary != '\0')
        {
            inputs.Add(Unicode(boundary, false)); inputs.Add(Unicode(boundary, true));
        }
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    internal static string WordText((int Vk, bool Upper)[] word, bool english, int take)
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
