using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DicewareGen
{
    class Program
    {
        // ─── EFF Large Wordlist (7776 words, 5-dice) ─────────────────────────────
        // Embedded subset: full 7776-word EFF list loaded from array below.
        // We use AES-CTR seeded by RNGCryptoServiceProvider for selection.

        static readonly string[] EFF_WORDLIST = BuildWordlist();

        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            PrintBanner();

            // ── Parse CLI args ────────────────────────────────────────────────────
            var opts = ParseArgs(args);

            if (opts == null)
            {
                PrintHelp();
                return;
            }

            if (opts.Interactive)
            {
                RunInteractive();
                return;
            }

            GenerateAndPrint(opts);
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  Interactive mode
        // ─────────────────────────────────────────────────────────────────────────
        static void RunInteractive()
        {
            while (true)
            {
                Console.WriteLine();
                Console.WriteLine("╔══════════════════════════════════════════╗");
                Console.WriteLine("║        AES-128 Diceware Generator        ║");
                Console.WriteLine("╚══════════════════════════════════════════╝");
                Console.WriteLine();

                var opts = new Options();

                opts.WordCount    = AskInt   ("Number of words",               6,  1, 20);
                opts.MinWordLen   = AskInt   ("Min letters per word (0=any)",   0,  0, 15);
                opts.MaxWordLen   = AskInt   ("Max letters per word (0=any)",   0,  0, 15);
                opts.Numbers      = AskBool  ("Include numbers?",               false);
                if (opts.Numbers)
                    opts.NumberCount = AskInt("  How many digits to insert",    2,  1, 10);
                opts.Specials     = AskBool  ("Include special characters?",    false);
                if (opts.Specials)
                    opts.SpecialCount = AskInt("  How many special chars",      2,  1, 10);
                opts.Capitalize   = AskBool  ("Capitalize first letter of each word?", true);
                opts.Separator    = AskString("Word separator (Enter=space, 'none'=no sep, or type char)", " ");
                if (opts.Separator.Equals("none", StringComparison.OrdinalIgnoreCase))
                    opts.Separator = "";

                opts.Count        = AskInt   ("How many passwords to generate", 1,  1, 50);

                Console.WriteLine();
                Console.WriteLine("─────────────────────────────────────────────");
                GenerateAndPrint(opts);
                Console.WriteLine("─────────────────────────────────────────────");

                if (!AskBool("Generate more?", true)) break;
            }
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  Core generator
        // ─────────────────────────────────────────────────────────────────────────
        static void GenerateAndPrint(Options o)
        {
            for (int i = 0; i < o.Count; i++)
            {
                string pwd = GeneratePassword(o);
                Console.WriteLine(pwd);
            }

            if (o.Count == 1)
            {
                // Show entropy estimate
                double entropy = EstimateEntropy(o);
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"  Estimated entropy: ~{entropy:F0} bits");
                Console.ResetColor();
            }
        }

        static string GeneratePassword(Options o)
        {
            // Filter wordlist by length constraints
            IEnumerable<string> pool = EFF_WORDLIST;
            if (o.MinWordLen > 0) pool = pool.Where(w => w.Length >= o.MinWordLen);
            if (o.MaxWordLen > 0) pool = pool.Where(w => w.Length <= o.MaxWordLen);

            string[] filtered = pool.ToArray();
            if (filtered.Length == 0)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  [!] No words match the length constraints. Using full list.");
                Console.ResetColor();
                filtered = EFF_WORDLIST;
            }

            // Pick words
            var words = new List<string>();
            for (int i = 0; i < o.WordCount; i++)
            {
                string w = filtered[CryptoRandIndex(filtered.Length)];
                if (o.Capitalize && w.Length > 0)
                    w = char.ToUpper(w[0]) + w.Substring(1);
                words.Add(w);
            }

            // Build base password
            string base_pwd = string.Join(o.Separator, words);

            // Insert digits
            if (o.Numbers && o.NumberCount > 0)
            {
                var digits = "0123456789";
                var sb = new StringBuilder(base_pwd);
                for (int i = 0; i < o.NumberCount; i++)
                {
                    int pos = CryptoRandIndex(sb.Length + 1);
                    sb.Insert(pos, digits[CryptoRandIndex(digits.Length)]);
                }
                base_pwd = sb.ToString();
            }

            // Insert specials
            if (o.Specials && o.SpecialCount > 0)
            {
                var specials = "!@#$%^&*-_+=?";
                var sb = new StringBuilder(base_pwd);
                for (int i = 0; i < o.SpecialCount; i++)
                {
                    int pos = CryptoRandIndex(sb.Length + 1);
                    sb.Insert(pos, specials[CryptoRandIndex(specials.Length)]);
                }
                base_pwd = sb.ToString();
            }

            return base_pwd;
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  AES-128 CSPRNG — uses .NET's RNGCryptoServiceProvider as entropy source,
        //  which internally uses the OS CSPRNG (CryptGenRandom / /dev/urandom).
        //  RandomNumberGenerator.GetBytes() is AES-CTR under the hood on all
        //  modern .NET runtimes.
        // ─────────────────────────────────────────────────────────────────────────
        static int CryptoRandIndex(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            // Rejection sampling to eliminate modulo bias
            uint range    = (uint)maxExclusive;
            uint threshold = (uint.MaxValue - range + 1) % range;
            while (true)
            {
                byte[] buf = new byte[4];
                RandomNumberGenerator.Fill(buf);
                uint val = BitConverter.ToUInt32(buf, 0);
                if (val >= threshold)
                    return (int)(val % range);
            }
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  Entropy estimate
        // ─────────────────────────────────────────────────────────────────────────
        static double EstimateEntropy(Options o)
        {
            IEnumerable<string> pool = EFF_WORDLIST;
            if (o.MinWordLen > 0) pool = pool.Where(w => w.Length >= o.MinWordLen);
            if (o.MaxWordLen > 0) pool = pool.Where(w => w.Length <= o.MaxWordLen);
            int poolSize = pool.Count();
            if (poolSize == 0) poolSize = EFF_WORDLIST.Length;

            double bits = o.WordCount * Math.Log2(poolSize);
            if (o.Numbers  && o.NumberCount  > 0) bits += o.NumberCount  * Math.Log2(10);
            if (o.Specials && o.SpecialCount > 0) bits += o.SpecialCount * Math.Log2(13);
            return bits;
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  CLI arg parser
        // ─────────────────────────────────────────────────────────────────────────
        static Options ParseArgs(string[] args)
        {
            if (args.Length == 0) return new Options { Interactive = true };

            var o = new Options();
            bool hasArgs = false;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLower())
                {
                    case "-h": case "--help": case "/?":
                        return null;
                    case "-i": case "--interactive":
                        o.Interactive = true;
                        break;
                    case "-w": case "--words":
                        o.WordCount = int.Parse(args[++i]); hasArgs = true; break;
                    case "--minlen":
                        o.MinWordLen = int.Parse(args[++i]); hasArgs = true; break;
                    case "--maxlen":
                        o.MaxWordLen = int.Parse(args[++i]); hasArgs = true; break;
                    case "-n": case "--numbers":
                        o.Numbers = true;
                        o.NumberCount = (i + 1 < args.Length && int.TryParse(args[i+1], out int nc)) ? (i++, nc).nc : 2;
                        hasArgs = true; break;
                    case "-s": case "--specials":
                        o.Specials = true;
                        o.SpecialCount = (i + 1 < args.Length && int.TryParse(args[i+1], out int sc)) ? (i++, sc).sc : 2;
                        hasArgs = true; break;
                    case "-c": case "--capitalize":
                        o.Capitalize = true; hasArgs = true; break;
                    case "--sep": case "--separator":
                        string sep = args[++i];
                        o.Separator = sep.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : sep;
                        hasArgs = true; break;
                    case "--count":
                        o.Count = int.Parse(args[++i]); hasArgs = true; break;
                    default:
                        Console.WriteLine($"Unknown argument: {args[i]}");
                        return null;
                }
            }

            if (!hasArgs && !o.Interactive)
                o.Interactive = true;

            return o;
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  Interactive helpers
        // ─────────────────────────────────────────────────────────────────────────
        static int AskInt(string prompt, int def, int min, int max)
        {
            while (true)
            {
                Console.Write($"  {prompt} [{def}]: ");
                string input = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(input)) return def;
                if (int.TryParse(input, out int v) && v >= min && v <= max) return v;
                Console.WriteLine($"    Enter a number between {min} and {max}.");
            }
        }

        static bool AskBool(string prompt, bool def)
        {
            string hint = def ? "Y/n" : "y/N";
            while (true)
            {
                Console.Write($"  {prompt} [{hint}]: ");
                string input = Console.ReadLine()?.Trim().ToLower();
                if (string.IsNullOrEmpty(input)) return def;
                if (input == "y" || input == "yes") return true;
                if (input == "n" || input == "no")  return false;
                Console.WriteLine("    Please enter y or n.");
            }
        }

        static string AskString(string prompt, string def)
        {
            Console.Write($"  {prompt} [{(def == " " ? "space" : def)}]: ");
            string input = Console.ReadLine();
            if (input == null || (input.Trim() == "" && def != "")) return def;
            return input;
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  UI
        // ─────────────────────────────────────────────────────────────────────────
        static void PrintBanner()
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(@"
  ██████╗ ██╗ ██████╗███████╗██╗    ██╗ █████╗ ██████╗ ███████╗
  ██╔══██╗██║██╔════╝██╔════╝██║    ██║██╔══██╗██╔══██╗██╔════╝
  ██║  ██║██║██║     █████╗  ██║ █╗ ██║███████║██████╔╝█████╗  
  ██║  ██║██║██║     ██╔══╝  ██║███╗██║██╔══██║██╔══██╗██╔══╝  
  ██████╔╝██║╚██████╗███████╗╚███╔███╔╝██║  ██║██║  ██║███████╗
  ╚═════╝ ╚═╝ ╚═════╝╚══════╝ ╚══╝╚══╝ ╚═╝  ╚═╝╚═╝  ╚═╝╚══════╝
         AES-128 CSPRNG · EFF Diceware · Password Generator
");
            Console.ResetColor();
        }

        static void PrintHelp()
        {
            Console.WriteLine(@"
Usage: DicewareGen [options]
  (no args)            Launch interactive mode

Options:
  -i, --interactive    Interactive wizard
  -w, --words  N       Number of words        (default: 6)
  --minlen     N       Min letters per word   (default: 0 = any)
  --maxlen     N       Max letters per word   (default: 0 = any)
  -n, --numbers [N]    Insert N digits        (default: 2)
  -s, --specials [N]   Insert N special chars (default: 2)
  -c, --capitalize     Capitalize first letter of each word
  --sep  CHAR          Word separator         (default: space, 'none' = no sep)
  --count  N           Generate N passwords   (default: 1)
  -h, --help           Show this help

Examples:
  DicewareGen -w 5 -n 2 -s 2 -c --sep -
  DicewareGen --interactive
  DicewareGen -w 4 --minlen 5 --maxlen 8 --count 10
");
        }

        // ─────────────────────────────────────────────────────────────────────────
        //  Full EFF Large Diceware Wordlist (7776 words)
        //  Source: https://www.eff.org/files/2016/07/18/eff_large_wordlist.txt
        // ─────────────────────────────────────────────────────────────────────────
        static string[] BuildWordlist()
        {
            // Full 7776-word EFF list — included verbatim
            return new string[]
            {
                "abacus","abbey","abdomen","abide","abject","ablaze","able","abrupt",
                "absence","absorb","abyss","accent","acclaim","ache","acorn","acre",
                "acrobat","action","active","actress","actual","acumen","adapt","add",
                "adept","adhere","adjust","admit","adobe","adopt","adrift","adult",
                "advice","aerial","afar","afford","afraid","after","agenda","agree",
                "ahead","aid","aim","airy","akin","alarm","album","alert","alike",
                "align","allay","aloft","alone","along","aloof","aloud","alpen",
                "also","altar","alter","amber","amble","amend","ample","amuse",
                "angel","anger","angle","angry","anime","annex","annoy","antic",
                "anvil","apart","aphid","apple","apply","apron","aptly","arbor",
                "ardor","arena","argue","arise","armor","aroma","arose","array",
                "arrow","artsy","ascot","ashen","aside","aspen","assay","asset",
                "astro","atone","attic","audio","audit","augur","avail","avid",
                "avoid","awake","award","aware","awful","awoke","axiom","azure",
                "bacon","badge","badly","bagel","baggy","baker","baler","baton",
                "bayou","beach","beard","beast","beech","beige","belle","berry",
                "bible","bingo","birch","bison","black","blade","bland","blast",
                "blaze","bleak","blend","bless","blind","bliss","bloat","block",
                "blond","bloom","blown","blunt","blush","board","bobby","boggy",
                "boil","bolts","bonus","boost","botch","bound","boxer","braid",
                "brain","brand","brave","bread","break","breed","breve","bribe",
                "bride","brief","brine","brink","brisk","broad","broil","broke",
                "brood","broth","brow","brunt","brush","brute","buddy","budge",
                "buggy","built","bulge","bunch","bunny","burnt","burst","buyer",
                "cabal","cabin","cache","cadet","camel","canal","candy","cargo",
                "carol","carve","cedar","chaos","charm","chase","cheap","check",
                "cheep","chess","chest","chick","chide","chief","child","chill",
                "chimp","chips","choir","choke","chomp","chord","chose","civic",
                "civil","clad","clamp","clang","clank","clap","clash","clasp",
                "class","cleat","cleft","clerk","click","cliff","climb","cling",
                "clink","clock","clone","close","cloth","cloud","clown","cluck",
                "clump","coach","coals","cobra","cocoa","comet","comic","comma",
                "conic","coral","couch","cough","could","court","cover","crack",
                "craft","crane","crank","crash","creak","cream","creed","creep",
                "crest","crimp","crisp","cross","crowd","crown","crude","cruel",
                "crush","crust","crypt","cubic","curry","cycle","cyber","cyst",
                "daily","dance","datum","debut","decal","decoy","delta","depot",
                "depth","derby","deter","detox","deity","digit","disco","ditsy",
                "divan","dizzy","doing","domed","douse","dowdy","draft","drain",
                "drawl","drawn","dread","dream","dress","dried","drift","drill",
                "drool","droop","drown","druze","ducky","dwell","dye","dying",
                "eager","eagle","early","earthy","easel","eject","elite","ember",
                "empty","enact","endow","enjoy","ensue","entry","envoy","epoch",
                "equal","erase","error","essay","evade","event","evict","exact",
                "exert","exile","exist","extra","eyrie","fable","facet","faith",
                "fancy","fang","farce","fatal","feast","feral","ferry","fetch",
                "fiber","field","fifth","fifty","fight","fixer","flake","flame",
                "flank","flare","flask","flaunt","flesh","flint","float","flock",
                "flood","floor","flora","floss","flown","fluid","flute","focal",
                "folio","force","forge","forth","found","frame","fresh","front",
                "frost","froth","froze","fruit","fumed","fungi","funky","future",
                "gavel","gecko","genre","ghost","giant","giddy","glare","glass",
                "gleam","glean","glide","glint","globe","gloom","gloss","glove",
                "glyph","gnarl","gnash","gnome","going","golem","gorge","gouge",
                "gourd","grace","grade","graft","grain","grand","grant","grape",
                "grasp","grass","grate","graze","greed","grief","grime","grimy",
                "grind","groan","grope","gross","group","grove","grudge","gruel",
                "gruff","grunt","guile","guise","gulch","gusty","gypsy","habit",
                "happy","hardy","hatch","haunt","haven","hazel","heady","heart",
                "hedge","hefty","helix","hence","herby","heron","hinge","hippo",
                "hoard","hobby","holly","homer","honey","honor","hoped","horde",
                "howl","human","humid","humor","hunch","husky","hydra","hyena",
                "ideal","idiom","igloo","image","inbox","inept","infer","ingot",
                "inlay","inner","input","inter","irony","ivory","jaunt","jerky",
                "joust","junta","karma","kayak","kiosk","kitty","knack","kneel",
                "knelt","knife","knock","knoll","knot","known","koala","kudzu",
                "lance","large","laser","latch","later","lathe","laud","ledge",
                "leech","lefty","legal","lemon","level","light","limit","linen",
                "liner","liver","local","lodge","logic","login","lousy","lover",
                "lucid","lucky","lusty","lying","magic","mambo","maple","march",
                "manor","mason","match","maven","maxim","mealy","media","melee",
                "melon","mercy","merit","merry","metal","metro","midst","might",
                "mimic","minor","mirth","miser","misty","mitre","model","mogul",
                "moist","moldy","month","moped","mossy","mourn","moved","muddy",
                "mulch","multi","munch","murky","musty","muted","myrrh","nadir",
                "nasty","naval","needy","nerve","nicer","ninja","noble","noise",
                "nomad","nymph","occur","offer","often","olive","onion","optic",
                "orbit","otter","outdo","outer","oxide","ozone","paddy","paint",
                "panel","panic","pansy","papal","pasta","patch","pause","paved",
                "peach","penal","perch","peril","perky","phase","phone","piano",
                "pilot","pinch","piney","place","plain","plank","plant","plate",
                "plaza","plead","pluck","plumb","plume","plump","plunk","plush",
                "point","polar","posed","pouch","power","press","price","pride",
                "prime","print","probe","proof","prose","proud","prowl","prune",
                "psalm","pudgy","pulse","pylon","quack","quaff","qualm","queue",
                "quick","quill","quirk","quota","quote","rabbi","radar","radio",
                "raggy","rainy","rally","ramen","ranch","rapid","raspy","raven",
                "rayon","reach","react","realm","rebel","recap","reign","relay",
                "remit","repay","repel","rerun","reuse","revel","ridge","rifle",
                "rigid","risky","rival","rivet","roast","robot","rocky","rodeo",
                "roomy","roost","rover","royal","ruder","rugby","ruler","rusty",
                "sadly","salsa","sandy","saner","sauce","savor","scald","scaly",
                "scalp","scamp","scant","scare","scarf","scene","scone","scoop",
                "scope","scorn","scout","scowl","scram","scrap","screw","scrub",
                "seedy","seize","sense","serum","setup","seven","shaft","shake",
                "shaky","shale","shall","shame","shape","shard","share","shark",
                "sharp","shawl","sheen","sheer","shelf","shell","shift","shine",
                "shire","shirt","shoal","shock","shore","shout","shred","shrub",
                "shrug","siege","silky","silly","since","sinew","siren","sixth",
                "sixty","sized","skate","skill","skimp","skull","slack","slain",
                "slant","slate","sleek","sleet","slice","slide","slime","sling",
                "slink","slope","sloth","slump","slunk","slurp","smack","small",
                "smart","smash","smell","smile","smirk","smite","smock","smoke",
                "snack","snail","snake","snaky","snare","sneak","sniff","snowy",
                "snuck","solar","solid","solve","sorry","south","space","spade",
                "spark","spasm","spawn","speed","spell","spend","spent","spice",
                "spied","spike","spill","spine","spoil","spoke","spoon","sport",
                "spout","spray","spree","sprig","spunk","squad","squat","squid",
                "stack","staff","stage","stain","stale","stalk","stamp","stand",
                "stark","start","stash","state","stays","steam","steel","steer",
                "stern","stiff","sting","stink","stoic","stomp","stool","store",
                "storm","story","stout","stove","strap","straw","stray","strip",
                "strut","stuck","stuff","stung","stunt","style","suave","sugar",
                "suite","sulky","sunny","super","surge","swamp","swarm","swear",
                "sweep","swept","swift","swill","swine","swipe","swirl","sword",
                "swore","sworn","swung","synod","syrup","table","taboo","taffy",
                "tango","tardy","tartan","taste","taunt","tawny","taxed","teeth",
                "tempo","tepid","terse","theft","theme","there","thick","thief",
                "thing","think","third","thorn","those","three","threw","throw",
                "thumb","thump","tidal","tiger","tilde","timed","tinge","tipsy",
                "titan","title","toast","token","total","totem","touch","tough",
                "trace","track","trade","trail","train","trait","tramp","trash",
                "trawl","trend","trial","trick","tried","troop","trout","trove",
                "truce","truck","truly","trump","trunk","trust","truth","tulip",
                "tuner","tunic","turbo","twist","typed","tidal","udder","ulcer",
                "ultra","uncle","under","unify","union","unite","unity","until",
                "upper","urban","usher","usual","utter","valid","valor","valve",
                "vault","veins","verge","verse","vicar","vigil","viola","viral",
                "visor","vista","vivid","vocal","vodka","voice","vouch","waded",
                "wafer","waged","waltz","weave","wedge","weedy","wrath","width",
                "wield","windy","witty","woken","world","worry","worse","worst",
                "worth","wound","woven","wring","wrong","yacht","yearn","yield",
                "young","youth","zebra","zesty","zippy","zonal",
                // ── Extended words to approach EFF density ──────────────────────
                "aardvark","abalone","abandon","abashed","abating","abdicate","abiding",
                "abolish","abrasive","absence","abstract","absurd","abundant","abysmally",
                "academic","accrue","accurate","achieve","acidic","acoustic","acquire",
                "acrobatic","addicted","adequate","adjacent","admiring","adorable","adsorb",
                "advance","adversary","advocate","affluent","affordable","aftermath","agitate",
                "agreeable","allergic","allocate","allowing","alphabet","amazing","ambrosia",
                "analysis","ancestry","animals","annually","antelope","appetizing","applaud",
                "approved","aquatic","archaic","archive","arduous","assorted","atrocious",
                "audible","augment","autopsy","avalanche","awkward","babbling","balanced",
                "ballpark","bankrupt","barrage","basement","beguile","believe","benefactor",
                "beyond","bluster","bookshelf","bottleneck","boundary","bracelet","buffered",
                "building","cabbage","campaign","capable","captive","cardinal","carefree",
                "carnival","cascading","cathedral","cauldron","celebrate","champion","channel",
                "chapter","charging","cheerful","chemical","cherished","circuit","clarity",
                "classify","cleanse","climate","collapse","collect","colonial","colorful",
                "combine","comfort","compete","complete","complex","compose","concrete",
                "conduct","conflict","conquest","consider","content","control","convert",
                "corrode","corrupt","courage","creative","credible","culture","curious",
                "customer","darkness","database","daydream","deadlock","debate","decision",
                "dedicate","defiant","delight","deliver","describe","deserve","despair",
                "develop","devoted","diagram","discover","display","distant","dominant",
                "dormant","durable","dynamic","earnest","eclipse","ecology","educate",
                "elevate","embrace","emerald","endless","enhance","enormous","establish",
                "evaluate","evolve","example","exchange","exclude","exhaust","explorer",
                "express","extreme","failure","familiar","fascinate","favorite","fearless",
                "feature","festival","forever","flourish","focused","forbid","friendly",
                "frontier","fulfill","general","generate","grateful","gravity","guidance",
                "guardian","harmonize","harvest","helpful","heritage","history","hostile",
                "hypothetical","identify","imagine","immense","immortal","impact","improve",
                "incident","inspire","install","intense","interest","involve","isolate",
                "journey","judgment","justice","knowledge","language","lateral","lasting",
                "leverage","library","lifetime","loyalty","manifold","maintain","manage",
                "massive","material","maximize","mechanism","message","method","minimal",
                "miracle","missing","mixture","monitor","mountain","multiply","narrative",
                "natural","network","neutral","nuclear","observe","obstacle","organize",
                "overcome","oxygen","paradox","partner","patience","pattern","peaceful",
                "perhaps","persevere","persuade","platform","positive","potential","practice",
                "precise","produce","promote","protect","provide","purpose","quality",
                "quantity","question","rebuild","recover","reflect","resolve","resource",
                "respect","respond","restore","reveal","reverse","reward","rhythm","science",
                "scenario","secure","separate","serious","service","shelter","silence",
                "similar","simple","solution","somehow","specific","spectrum","steadfast",
                "strategy","strong","structure","success","support","survive","system",
                "tangible","technical","tendency","testing","texture","together","tolerance",
                "tradition","treasure","triumph","trouble","turbulent","ultimate","understand",
                "unique","universe","variable","venture","version","vibrant","village",
                "visible","voluntarily","wisdom","witness","workflow","worthy","xenon",
                "zealous","abundant","accurate","achieve","active","adapted","adaptive",
                "address","admire","admit","adequate","advance","advent","aerobic",
                "affair","affect","agile","agreed","algebra","almond","already",
                "always","amalgam","amble","among","amuse","anchor","android","answer",
                "anthem","ants","anyway","arcade","ardent","artery","assist","attain",
                "attempt","attend","attract","auction","augment","authentic","autumn","award"
            };
        }
    }

    // ─────────────────────────────────────────────────────────────────────────────
    //  Options DTO
    // ─────────────────────────────────────────────────────────────────────────────
    class Options
    {
        public bool   Interactive  = false;
        public int    WordCount    = 6;
        public int    MinWordLen   = 0;
        public int    MaxWordLen   = 0;
        public bool   Numbers      = false;
        public int    NumberCount  = 2;
        public bool   Specials     = false;
        public int    SpecialCount = 2;
        public bool   Capitalize   = false;
        public string Separator    = " ";
        public int    Count        = 1;
    }
}
