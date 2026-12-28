// Console test for CraftParser — compiled separately, not part of AutoCraft.exe.
// Build: csc /target:exe /main:AutoCraft.ParserTest /out:ParserTest.exe /r:System.Web.Extensions.dll AutoCraft.cs Waystone.cs WaystoneForm.cs Tablet.cs TabletForm.cs TestParser.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AutoCraft
{
    public static class ParserTest
    {
        static int fails;

        static void Check(bool ok, string what)
        {
            if (ok) { Console.WriteLine("PASS  " + what); }
            else { Console.WriteLine("FAIL  " + what); fails++; }
        }

        public static int Main()
        {
            // --- sample 1: the user's exact example ---
            string sample1 =
                "Item Class: Amulets\r\n" +
                "Rarity: Rare\r\n" +
                "Entropy Charm\r\n" +
                "Absent Amulet\r\n" +
                "--------\r\n" +
                "Requires: Level 58\r\n" +
                "--------\r\n" +
                "Item Level: 80\r\n" +
                "--------\r\n" +
                "{ Implicit Modifier }\r\n" +
                "-1 Prefix Modifier allowed\r\n" +
                "-1 Suffix Modifier allowed\r\n" +
                "--------\r\n" +
                "Grants Skill: Level 18 Eternal Rage\r\n" +
                "--------\r\n" +
                "{ Prefix Modifier \"Beryl\" (Tier: 13) — Mana }\r\n" +
                "+13(10-14) to maximum Mana\r\n" +
                "--------\r\n" +
                "We grasp the eternal unborn...\r\n";

            List<AffixBlock> b1 = CraftParser.Parse(sample1);
            Check(b1.Count == 1, "sample1: exactly one affix block (implicit ignored)");
            if (b1.Count == 1)
            {
                Check(b1[0].Affix == "prefix", "sample1: affix is prefix");
                Check(b1[0].Tier == 13, "sample1: tier 13 parsed");
                Check(b1[0].Name == "Beryl", "sample1: name Beryl parsed");
                Check(b1[0].Norm.Count == 1 && b1[0].Norm[0] == "+# to maximum mana",
                    "sample1: normalized to '+# to maximum mana' (got: " +
                    (b1[0].Norm.Count > 0 ? b1[0].Norm[0] : "<none>") + ")");
            }

            // --- sample 2: multiple affixes, decimals, augmented tag, hybrid line ---
            string sample2 =
                "Item Class: Amulets\r\n" +
                "Rarity: Rare\r\n" +
                "Test Amulet\r\n" +
                "--------\r\n" +
                "{ Prefix Modifier \"Healthy\" (Tier: 6) — Life }\r\n" +
                "+43(40-59) to maximum Life\r\n" +
                "--------\r\n" +
                "{ Suffix Modifier \"of the Newt\" (Tier: 9) — Life }\r\n" +
                "2.7(2.1-3) Life Regeneration per second (augmented)\r\n" +
                "--------\r\n" +
                "{ Suffix Modifier \"of the Prodigy\" (Tier: 1) }\r\n" +
                "+12(9-15) to Strength and Intelligence\r\n";

            List<AffixBlock> b2 = CraftParser.Parse(sample2);
            Check(b2.Count == 3, "sample2: three affix blocks");
            if (b2.Count == 3)
            {
                Check(b2[0].Norm[0] == "+# to maximum life", "sample2: life prefix normalized");
                Check(b2[1].Norm[0] == "# life regeneration per second",
                    "sample2: decimal + (augmented) normalized (got: " + b2[1].Norm[0] + ")");
                Check(b2[2].Norm[0] == "+# to strength and intelligence", "sample2: hybrid line normalized");
                Check(b2[2].Tier == 1, "sample2: tier 1 parsed on third block");
            }

            // --- normalization of mod-file text matches game text ---
            Check(CraftParser.Normalize("+# to maximum Mana") == "+# to maximum mana",
                "mod file text normalizes to same key");
            Check(CraftParser.Normalize("+13(10-14) to maximum Mana") == CraftParser.Normalize("+# to maximum Mana"),
                "game line == mod file line after normalization");
            Check(CraftParser.Normalize("#% increased Rarity of Items found") ==
                  CraftParser.Normalize("15% increased Rarity of Items found"),
                "rarity mod matches");
            Check(CraftParser.Normalize("+#% to all Elemental Resistances") ==
                  CraftParser.Normalize("+12(9-11)% to all Elemental Resistances"),
                "percent range mod matches");

            // --- matching rules ---
            var rules = new List<MatchRule>
            {
                new MatchRule { Affix = "prefix", NormMod = CraftParser.Normalize("+# to maximum Mana"), MaxTier = 0, Display = "mana any" }
            };
            MatchRule hit;
            AffixBlock hb = CraftParser.FindMatch(b1, rules, out hit);
            Check(hb != null, "match: mana prefix any tier matches sample1");

            rules[0].MaxTier = 5; // T13 is worse than T5 -> no match
            hb = CraftParser.FindMatch(b1, rules, out hit);
            Check(hb == null, "match: mana prefix maxTier 5 rejects T13");

            rules[0].MaxTier = 13;
            hb = CraftParser.FindMatch(b1, rules, out hit);
            Check(hb != null, "match: mana prefix maxTier 13 accepts T13");

            // affix mismatch: same text as suffix rule should not match a prefix block
            var wrongAffix = new List<MatchRule>
            {
                new MatchRule { Affix = "suffix", NormMod = CraftParser.Normalize("+# to maximum Mana"), MaxTier = 0, Display = "x" }
            };
            hb = CraftParser.FindMatch(b1, wrongAffix, out hit);
            Check(hb == null, "match: suffix rule does not match prefix block");

            // --- mods.json loads and covers the sample mods ---
            string modsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mods.json");
            if (File.Exists(modsPath))
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var entries = ser.Deserialize<List<ModEntry>>(File.ReadAllText(modsPath, Encoding.UTF8));
                Check(entries.Count > 100, "mods.json: parsed " + entries.Count + " entries");
                bool hasMana = entries.Any(x => x.affix == "prefix" &&
                    CraftParser.Normalize(x.mod) == "+# to maximum mana" && x.tier == 13);
                Check(hasMana, "mods.json: contains '+# to maximum Mana' prefix T13");
                int uniq = entries.Where(x => x.affix == "prefix" || x.affix == "suffix")
                    .Select(x => x.affix + "|" + x.mod).Distinct().Count();
                Console.WriteLine("INFO  unique prefix/suffix mods: " + uniq);
            }
            else
            {
                Console.WriteLine("INFO  mods.json not found next to test exe — skipping file checks");
            }

            Console.WriteLine(fails == 0 ? "ALL TESTS PASSED" : fails + " TEST(S) FAILED");
            return fails == 0 ? 0 : 1;
        }
    }
}
