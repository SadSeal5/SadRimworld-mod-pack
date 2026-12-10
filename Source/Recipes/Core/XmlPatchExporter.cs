using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using UnityEngine;
using Verse;
using RimWorld;

namespace SadSeal.MegaMod.Recipes
{
    public static class XmlPatchExporter
    {
        private static string Dir => Path.Combine(GenFilePaths.ConfigFolderPath, "SadSealMegaMod");
        private static string FilePath => Path.Combine(Dir, "GeneratedPatches.xml");

        public static void ExportAll()
        {
            var tweaks = RecipesModule.ModSettings?.tweaks;
            if (tweaks == null || tweaks.Count == 0)
            {
                Messages.Message("MegaMod_ExportXmlEmpty".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var ops = new StringBuilder(1024);

            for (int i = 0; i < tweaks.Count; i++)
            {
                var tw = tweaks[i];
                if (string.IsNullOrEmpty(tw?.recipeDefName)) continue;
                if (CustomRecipeManager.IsCustomRecipe(tw.recipeDefName)) continue;

                var r = DefDatabase<RecipeDef>.GetNamed(tw.recipeDefName, false);
                if (r == null) continue;

                string escapedDefName = EscapeXml(tw.recipeDefName);
                string xpath = "Defs/RecipeDef[defName=\"" + escapedDefName + "\"]";

                if (!string.IsNullOrEmpty(tw.newLabel))
                {
                    Repl(ops, xpath, xpath + "/label", "<label>" + EscapeXml(tw.newLabel) + "</label>");
                }

                if (tw.newWorkAmount >= 0f)
                {
                    Repl(ops, xpath, xpath + "/workAmount",
                        "<workAmount>" + tw.newWorkAmount.ToString("0.##", CultureInfo.InvariantCulture) + "</workAmount>");
                }

                if (tw.hasCustomIngredients && tweakCustom(tw))
                {
                    var ingXml = new StringBuilder();
                    ingXml.AppendLine("<ingredients>");
                    for (int j = 0; j < tw.customIngredients.Count; j++)
                    {
                        var item = tw.customIngredients[j];
                        ingXml.AppendLine("      <li>");
                        ingXml.AppendLine("        <filter><thingDefs>");

                        if (item.isFilter && item.filterDefNames != null && item.filterDefNames.Count > 0)
                        {
                            for (int d = 0; d < item.filterDefNames.Count; d++)
                            {
                                ingXml.AppendLine("          <li>" + EscapeXml(item.filterDefNames[d]) + "</li>");
                            }
                        }
                        else if (!string.IsNullOrEmpty(item.thingDefName))
                        {
                            ingXml.AppendLine("          <li>" + EscapeXml(item.thingDefName) + "</li>");
                        }

                        ingXml.AppendLine("        </thingDefs></filter>");
                        ingXml.AppendLine("        <count>" + Mathf.Max(0.01f, item.count).ToString("0.##", CultureInfo.InvariantCulture) + "</count>");
                        ingXml.AppendLine("      </li>");
                    }
                    ingXml.Append("    </ingredients>");
                    Repl(ops, xpath, xpath + "/ingredients", ingXml.ToString());
                }

                if (tw.disabled)
                {
                    // Remove the recipe from workbenches both via recipeUsers and
                    // via any ThingDef/recipes entries that already reference it.
                    ops.AppendLine(Remove(xpath + "/recipeUsers"));
                    ops.AppendLine(Remove("Defs/ThingDef/recipes/li[text()=\"" + escapedDefName + "\"]"));
                }
            }

            if (ops.Length == 0)
            {
                Messages.Message("MegaMod_ExportXmlEmpty".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Directory.CreateDirectory(Dir);
            var sb = new StringBuilder(ops.Length + 64);
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Patch>");
            sb.Append(ops);
            sb.AppendLine("</Patch>");
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            Messages.Message("MegaMod_ExportXmlSuccess".Translate(FilePath), MessageTypeDefOf.PositiveEvent, false);
        }

        private static bool tweakCustom(RecipeTweak tw)
        {
            return tw.customIngredients != null && tw.customIngredients.Count > 0;
        }

        private static string EscapeXml(string value)
        {
            return SecurityElement.Escape(value ?? string.Empty);
        }

        private static void Repl(StringBuilder sb, string parentXpath, string targetXpath, string val)
        {
            sb.AppendLine("  <Operation Class=\"PatchOperationConditional\">");
            sb.AppendLine("    <xpath>" + targetXpath + "</xpath>");
            sb.AppendLine("    <match Class=\"PatchOperationReplace\">");
            sb.AppendLine("      <xpath>" + targetXpath + "</xpath>");
            sb.AppendLine("      <value>" + val + "</value>");
            sb.AppendLine("    </match>");
            sb.AppendLine("    <nomatch Class=\"PatchOperationAdd\" success=\"Always\">");
            sb.AppendLine("      <xpath>" + parentXpath + "</xpath>");
            sb.AppendLine("      <value>" + val + "</value>");
            sb.AppendLine("    </nomatch>");
            sb.AppendLine("  </Operation>");
        }

        private static string Remove(string xpath)
        {
            // success="Always" keeps the generated patch quiet when the target
            // node does not exist (e.g. a recipe without recipeUsers).
            return "  <Operation Class=\"PatchOperationRemove\" success=\"Always\">\n    <xpath>" + xpath + "</xpath>\n  </Operation>";
        }
    }
}
