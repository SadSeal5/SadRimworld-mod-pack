using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace SadSeal.MegaMod.Recipes.UI
{
    public class WorkingIngredient
    {
        public string ThingDefName;
        public string Label;
        public float Count = 1f;
        public string CountBuffer;
        public bool IsFilter;
        public List<string> FilterDefNames;
    }

    public class Dialog_RecipeTweaker : Window
    {
        public override Vector2 InitialSize => new Vector2(980f, 680f);
        private const float LEFT_W = 290f, ROW_H = 26f, HDR_H = 24f, SEARCH_H = 28f, GAP = 6f, BTN_H = 32f, LBL_W = 104f, SPINNER_W = 26f, COUNT_W = 44f, ING_ROW_H = 30f;
        private static readonly Color ColHeader = new Color(0.13f, 0.13f, 0.13f, 1f), ColRowAlt = new Color(0.1f, 0.1f, 0.1f, 0.35f), ColSelected = new Color(0.3f, 0.2f, 0.04f, 1f), ColGray = new Color(0.6f, 0.6f, 0.6f, 1f);

        private Vector2 _listScroll;
        private Vector2 _ingScrollPos;
        private float _totalListH;
        private string _searchText = string.Empty, _prevSearch;
        private List<ModRecipeGroup> _currentFiltered;
        private RecipeDef _selected;

        private string _editLabel, _editWork, _initialWorkText;
        private float _baselineWorkAmount;
        private bool _editDisabled;
        private bool _ingredientsDirty;
        private List<WorkingIngredient> _workingIngredients = new List<WorkingIngredient>();

        public Dialog_RecipeTweaker()
        {
            doCloseX = true;
            resizeable = true;
            draggable = true;
            RecipeCache.EnsureBuilt();
            RefreshFilter();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (_searchText != _prevSearch) { RefreshFilter(); _prevSearch = _searchText; }

            if (Widgets.ButtonText(new Rect(inRect.x, inRect.y, 160f, 30f), "MegaMod_Recipe_AddCustom".Translate()))
            {
                if (RecipesModule.Instance?.IsEnabled != true)
                {
                    Messages.Message("MegaMod_Disabled".Translate(), MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    Find.WindowStack.Add(new Dialog_CreateCustomRecipe(() =>
                    {
                        RefreshFilter();
                    }));
                }
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x + 175f, inRect.y + 2f, 450f, 30f), "MegaMod_RecipeTweaker_Title".Translate());
            Text.Font = GameFont.Small;

            float cy = inRect.y + 36f, ch = inRect.height - 36f;
            var leftR = new Rect(inRect.x, cy, LEFT_W, ch);
            var divX = inRect.x + LEFT_W + GAP;
            var rightR = new Rect(divX + 1f + GAP, cy, inRect.width - LEFT_W - GAP * 2f - 1f, ch);

            Widgets.DrawLineVertical(divX, cy, ch);
            DrawLeft(leftR);
            DrawRight(rightR);
        }

        private void DrawLeft(Rect rect)
        {
            _searchText = Widgets.TextField(new Rect(rect.x, rect.y, rect.width, SEARCH_H), _searchText);
            var outer = new Rect(rect.x, rect.y + SEARCH_H + GAP, rect.width, rect.height - SEARCH_H - GAP);
            var view = new Rect(0f, 0f, outer.width - 16f, _totalListH);
            Widgets.BeginScrollView(outer, ref _listScroll, view);
            float y = 0f, visTop = _listScroll.y, visBot = _listScroll.y + outer.height;

            if (_currentFiltered != null)
            {
                for (int g = 0; g < _currentFiltered.Count; g++)
                {
                    var entry = _currentFiltered[g];
                    if (y + HDR_H > visTop && y < visBot)
                    {
                        Widgets.DrawBoxSolid(new Rect(0f, y, view.width, HDR_H), ColHeader);
                        GUI.color = ColGray; Text.Font = GameFont.Tiny;
                        Widgets.Label(new Rect(5f, y + 4f, view.width - 5f, HDR_H), entry.ModName.ToUpperInvariant());
                        Text.Font = GameFont.Small; GUI.color = Color.white;
                    }
                    y += HDR_H;

                    for (int i = 0; i < entry.Recipes.Count; i++)
                    {
                        var r = entry.Recipes[i];
                        if (y + ROW_H > visTop && y < visBot)
                        {
                            var rowR = new Rect(0f, y, view.width, ROW_H);
                            if (r == _selected) Widgets.DrawBoxSolid(rowR, ColSelected);
                            else if (i % 2 == 1) Widgets.DrawBoxSolid(rowR, ColRowAlt);
                            if (Mouse.IsOver(rowR)) Widgets.DrawHighlight(rowR);

                            bool isCust = CustomRecipeManager.IsCustomRecipe(r.defName);
                            bool hasTweak = HasTweak(r.defName);
                            var iconR = new Rect(4f, y + 5f, 16f, 16f);
                            if (r.UIIcon != null) GUI.DrawTexture(iconR, r.UIIcon);

                            var txtR = new Rect(24f, y + 3f, view.width - 28f, ROW_H - 3f);
                            if (isCust) GUI.color = Color.cyan;
                            else if (hasTweak) GUI.color = Color.yellow;
                            Widgets.Label(txtR, r.LabelCap);
                            if (isCust || hasTweak) GUI.color = Color.white;

                            if (Widgets.ButtonInvisible(rowR)) SelectRecipe(r);
                        }
                        y += ROW_H;
                    }
                }
            }
            Widgets.EndScrollView();
        }

        private bool HasTweak(string defName)
        {
            var tweaks = RecipesModule.ModSettings?.tweaks;
            if (tweaks == null) return false;
            for (int i = 0; i < tweaks.Count; i++)
                if (tweaks[i].recipeDefName == defName && !tweaks[i].IsVanilla) return true;
            return false;
        }

        private void DrawRight(Rect rect)
        {
            if (_selected == null)
            {
                GUI.color = ColGray;
                Widgets.Label(new Rect(rect.x + 12f, rect.y + 20f, 300f, 24f), "MegaMod_Recipe_SelectFromLeft".Translate());
                GUI.color = Color.white;
                return;
            }

            float y = rect.y, w = rect.width;
            bool isCustom = CustomRecipeManager.IsCustomRecipe(_selected.defName);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, y, w - (isCustom ? 120f : 0f), 28f), _selected.LabelCap);
            if (isCustom)
            {
                GUI.color = Color.cyan;
                Widgets.Label(new Rect(rect.x + w - 110f, y + 2f, 110f, 26f), "MegaMod_Recipe_CustomBadge".Translate());
                GUI.color = Color.white;
            }
            Text.Font = GameFont.Small;
            y += 32f;

            GUI.color = ColGray;
            Widgets.Label(new Rect(rect.x, y, w, 20f), "MegaMod_Recipe_DefAndMod".Translate(_selected.defName, _selected.modContentPack?.Name ?? "MegaMod_Recipe_Vanilla".Translate().ToString()));
            GUI.color = Color.white;
            y += 24f;
            Widgets.DrawLineHorizontal(rect.x, y, w);
            y += GAP * 2;

            Widgets.Label(new Rect(rect.x, y + 2f, LBL_W, 24f), "MegaMod_Recipe_Label".Translate());
            _editLabel = Widgets.TextField(new Rect(rect.x + LBL_W, y, w - LBL_W, 24f), _editLabel);
            y += 24f + GAP;

            Widgets.Label(new Rect(rect.x, y + 2f, LBL_W, 24f), "MegaMod_Recipe_WorkAmount".Translate());
            _editWork = Widgets.TextField(new Rect(rect.x + LBL_W, y, 100f, 24f), _editWork);
            y += 24f + GAP;

            Widgets.CheckboxLabeled(new Rect(rect.x, y, 240f, 24f), "MegaMod_Recipe_Disable".Translate(), ref _editDisabled);
            y += 24f + GAP * 2;

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x, y, 200f, 26f), "MegaMod_Recipe_Ingredients".Translate());
            Text.Font = GameFont.Small;

            if (Widgets.ButtonText(new Rect(rect.x + w - 140f, y, 140f, 26f), "MegaMod_Recipe_AddIngredient".Translate()))
            {
                Find.WindowStack.Add(new Dialog_IngredientPicker(td =>
                {
                    _workingIngredients.Add(new WorkingIngredient
                    {
                        ThingDefName = td.defName,
                        Label = td.LabelCap,
                        Count = 1f,
                        CountBuffer = "1"
                    });
                    _ingredientsDirty = true;
                }));
            }
            y += 30f;

            float listH = Mathf.Max(0f, rect.height - (y - rect.y) - (BTN_H + GAP * 2));
            var ingR = new Rect(rect.x, y, w, listH);
            Widgets.DrawMenuSection(ingR);

            var ingOutR = ingR.ContractedBy(4f);
            float totalIngH = _workingIngredients.Count * ING_ROW_H;
            float ingViewW = ingOutR.width - (totalIngH > ingOutR.height ? 16f : 0f);
            var ingViewR = new Rect(0f, 0f, ingViewW, totalIngH);

            Widgets.BeginScrollView(ingOutR, ref _ingScrollPos, ingViewR);
            float visTop = _ingScrollPos.y;
            float visBot = _ingScrollPos.y + ingOutR.height;

            for (int i = 0; i < _workingIngredients.Count; i++)
            {
                float iy = i * ING_ROW_H;
                if (iy + ING_ROW_H <= visTop || iy >= visBot) continue;

                var ing = _workingIngredients[i];
                var rowR = new Rect(0f, iy, ingViewR.width, 28f);
                if (i % 2 == 1) Widgets.DrawBoxSolid(rowR, ColRowAlt);

                Widgets.Label(new Rect(rowR.x + 4f, iy + 4f, rowR.width - 240f, 22f), ing.Label);
                DrawIngredientCountControls(rowR, ing, 210f, ref _ingredientsDirty);

                if (Widgets.ButtonText(new Rect(rowR.x + rowR.width - 70f, iy + 2f, 65f, 24f), "MegaMod_Delete".Translate()))
                {
                    _workingIngredients.RemoveAt(i);
                    _ingredientsDirty = true;
                    i--;
                }
            }

            Widgets.EndScrollView();

            float by = rect.y + rect.height - BTN_H;
            if (Widgets.ButtonText(new Rect(rect.x, by, 120f, BTN_H), "MegaMod_Save".Translate())) SaveChanges();
            if (Widgets.ButtonText(new Rect(rect.x + 130f, by, 150f, BTN_H), "MegaMod_Recipe_ResetToFactory".Translate())) ResetToFactory();

            if (isCustom)
            {
                GUI.color = new Color(1f, 0.4f, 0.4f);
                if (Widgets.ButtonText(new Rect(rect.x + rect.width - 120f, by, 120f, BTN_H), "MegaMod_Recipe_DeleteCustom".Translate()))
                {
                    var customData = CustomRecipeManager.GetCustomRecipe(_selected.defName);
                    if (customData != null)
                    {
                        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                            "MegaMod_Recipe_DeleteConfirm".Translate(_selected.LabelCap),
                            () =>
                            {
                                CustomRecipeManager.RemoveCustomRecipe(customData);
                                _selected = null;
                                RefreshFilter();
                                Messages.Message("MegaMod_Recipe_CustomDeleted".Translate(), MessageTypeDefOf.PositiveEvent, false);
                            },
                            destructive: true
                        ));
                    }
                }
                GUI.color = Color.white;
            }
        }

        private void RefreshFilter()
        {
            _currentFiltered = RecipeCache.GetFiltered(_searchText);
            _totalListH = 0f;
            if (_currentFiltered != null)
            {
                for (int i = 0; i < _currentFiltered.Count; i++)
                    _totalListH += HDR_H + _currentFiltered[i].Recipes.Count * ROW_H;
            }
        }

        private static RecipeTweak FindTweak(string defName)
        {
            var tweaks = RecipesModule.ModSettings?.tweaks;
            if (tweaks == null) return null;
            for (int i = 0; i < tweaks.Count; i++)
            {
                if (tweaks[i].recipeDefName == defName) return tweaks[i];
            }
            return null;
        }

        private void SelectRecipe(RecipeDef r)
        {
            _selected = r;
            _ingScrollPos = Vector2.zero;
            bool isCustom = CustomRecipeManager.IsCustomRecipe(r.defName);
            if (!isCustom)
            {
                RecipePatchApplier.EnsureVanillaSaved(r);
            }
            var tw = FindTweak(r.defName) ?? new RecipeTweak { recipeDefName = r.defName };

            _editLabel = tw.newLabel ?? r.LabelCap.ToString();

            float rawVanillaWork = !isCustom && RecipePatchApplier.VanillaSnapshots.TryGetValue(r.defName, out var workSnap)
                ? workSnap.WorkAmount
                : r.workAmount;
            _baselineWorkAmount = GetEffectiveWorkAmount(r, rawVanillaWork);
            float displayWork = tw.newWorkAmount >= 0f ? tw.newWorkAmount : _baselineWorkAmount;
            _initialWorkText = displayWork.ToString("0.##", CultureInfo.InvariantCulture);
            _editWork = _initialWorkText;
            _editDisabled = tw.disabled;

            _workingIngredients.Clear();
            _ingredientsDirty = false;
            if (tw.hasCustomIngredients && tw.customIngredients != null)
            {
                for (int i = 0; i < tw.customIngredients.Count; i++)
                {
                    var s = tw.customIngredients[i];
                    float count = Mathf.Max(0.01f, s.count);
                    _workingIngredients.Add(new WorkingIngredient
                    {
                        ThingDefName = s.thingDefName,
                        Label = s.filterLabel,
                        Count = count,
                        CountBuffer = count.ToString("0.##", CultureInfo.InvariantCulture),
                        IsFilter = s.isFilter,
                        FilterDefNames = s.filterDefNames != null ? new List<string>(s.filterDefNames) : new List<string>()
                    });
                }
            }
            else if (r.ingredients != null)
            {
                for (int i = 0; i < r.ingredients.Count; i++)
                {
                    var ing = r.ingredients[i];
                    float count = Mathf.Max(0.01f, ing.GetBaseCount());
                    if (ing.IsFixedIngredient)
                    {
                        var td = ing.FixedIngredient;
                        _workingIngredients.Add(new WorkingIngredient
                        {
                            ThingDefName = td?.defName,
                            Label = td?.LabelCap ?? ing.filter.Summary,
                            Count = count,
                            CountBuffer = count.ToString("0.##", CultureInfo.InvariantCulture)
                        });
                    }
                    else
                    {
                        // Keep the whole filter (e.g. "any meat") instead of
                        // collapsing it to an arbitrary single thing def.
                        _workingIngredients.Add(new WorkingIngredient
                        {
                            ThingDefName = null,
                            Label = ing.filter.Summary,
                            Count = count,
                            CountBuffer = count.ToString("0.##", CultureInfo.InvariantCulture),
                            IsFilter = true,
                            FilterDefNames = ing.filter.AllowedThingDefs.Select(d => d.defName).ToList()
                        });
                    }
                }
            }
        }

        private static float GetEffectiveWorkAmount(RecipeDef r, float rawWorkAmount)
        {
            float work = rawWorkAmount;
            if (work < 0f && r.products != null && r.products.Count > 0 && r.products[0].thingDef != null)
            {
                work = r.products[0].thingDef.GetStatValueAbstract(StatDefOf.WorkToMake);
            }
            if (work < 0f) work = 450f;
            return work;
        }

        private void SaveChanges()
        {
            if (_selected == null) return;
            if (RecipesModule.Instance?.IsEnabled != true)
            {
                Messages.Message("MegaMod_Disabled".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (!TryParseFloat(_editWork, out var wp) || wp <= 0f)
            {
                Messages.Message("MegaMod_Recipe_ErrInvalidWork".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            if (_ingredientsDirty && _workingIngredients.Count == 0)
            {
                Messages.Message("MegaMod_Recipe_ErrNoIngredients".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var settings = RecipesModule.ModSettings;
            var customData = CustomRecipeManager.GetCustomRecipe(_selected.defName);
            if (customData != null)
            {
                if (!string.IsNullOrWhiteSpace(_editLabel)) customData.label = _editLabel.Trim();
                customData.workAmount = wp;

                if (_ingredientsDirty)
                {
                    customData.ingredients.Clear();
                    for (int i = 0; i < _workingIngredients.Count; i++)
                    {
                        var wi = _workingIngredients[i];
                        float count = Mathf.Max(0.01f, wi.Count);
                        wi.Count = count;
                        wi.CountBuffer = count.ToString("0.##", CultureInfo.InvariantCulture);
                        customData.ingredients.Add(new SavedIngredient
                        {
                            thingDefName = wi.ThingDefName,
                            filterLabel = wi.Label,
                            count = count,
                            isFilter = wi.IsFilter,
                            filterDefNames = wi.FilterDefNames != null ? new List<string>(wi.FilterDefNames) : new List<string>()
                        });
                    }
                }

                if (_editDisabled)
                {
                    var tw = settings.GetOrCreate(_selected.defName);
                    tw.newLabel = null;
                    tw.newWorkAmount = -1f;
                    tw.hasCustomIngredients = false;
                    tw.customIngredients.Clear();
                    tw.disabled = true;
                }
                else
                {
                    settings?.tweaks?.RemoveAll(t => t.recipeDefName == _selected.defName);
                }

                RecipePatchApplier.VanillaSnapshots.Remove(_selected.defName);
                if (CustomRecipeManager.BuildAndRegister(customData, true) == null)
                {
                    Messages.Message("MegaMod_Recipe_ErrNoProduct".Translate(), MessageTypeDefOf.RejectInput, false);
                    return;
                }

                _initialWorkText = customData.workAmount.ToString("0.##", CultureInfo.InvariantCulture);
                _editWork = _initialWorkText;
            }
            else
            {
                var tw = settings.GetOrCreate(_selected.defName);

                RecipePatchApplier.EnsureVanillaSaved(_selected);
                string vanillaLabel = RecipePatchApplier.VanillaSnapshots.TryGetValue(_selected.defName, out var snap)
                    ? snap.Label
                    : _selected.defName;

                tw.newLabel = (!string.IsNullOrEmpty(_editLabel) &&
                               !string.Equals(_editLabel, vanillaLabel, StringComparison.OrdinalIgnoreCase))
                    ? _editLabel
                    : null;

                bool workTextChanged = !string.Equals(_editWork?.Trim(), _initialWorkText, StringComparison.Ordinal);
                if (workTextChanged)
                {
                    tw.newWorkAmount = Mathf.Abs(wp - _baselineWorkAmount) < 0.001f ? -1f : wp;
                }

                tw.disabled = _editDisabled;

                // Only rebuild the ingredient list when the user actually changed it.
                // Otherwise filter-based ingredients (e.g. "any meat") would be
                // flattened into a single thing def on every save.
                if (_ingredientsDirty)
                {
                    tw.hasCustomIngredients = true;
                    tw.customIngredients.Clear();
                    for (int i = 0; i < _workingIngredients.Count; i++)
                    {
                        var wi = _workingIngredients[i];
                        float count = Mathf.Max(0.01f, wi.Count);
                        wi.Count = count;
                        wi.CountBuffer = count.ToString("0.##", CultureInfo.InvariantCulture);
                        tw.customIngredients.Add(new SavedIngredient
                        {
                            thingDefName = wi.ThingDefName,
                            filterLabel = wi.Label,
                            count = count,
                            isFilter = wi.IsFilter,
                            filterDefNames = wi.FilterDefNames != null ? new List<string>(wi.FilterDefNames) : new List<string>()
                        });
                    }
                }

                RecipePatchApplier.ApplyTweak(_selected, tw);
                RecipeCache.Rebuild();
                float savedDisplayWork = tw.newWorkAmount >= 0f ? tw.newWorkAmount : _baselineWorkAmount;
                _initialWorkText = savedDisplayWork.ToString("0.##", CultureInfo.InvariantCulture);
                _editWork = _initialWorkText;
            }

            _ingredientsDirty = false;
            settings.PruneVanilla();
            settings.Write();
            RefreshFilter();
            if (RecipesModule.Instance?.IsEnabled == true)
            {
                Messages.Message("MegaMod_Recipe_Updated".Translate(_selected.LabelCap), MessageTypeDefOf.PositiveEvent, false);
            }
        }

        internal static void DrawIngredientCountControls(Rect rowR, WorkingIngredient ing, float minusOffsetFromRight, ref bool dirty)
        {
            float baseX = rowR.x + rowR.width - minusOffsetFromRight;
            float y = rowR.y + 2f;

            if (Widgets.ButtonText(new Rect(baseX, y, SPINNER_W, 24f), "-"))
            {
                float step = ing.Count > 1f ? 1f : 0.1f;
                float next = Mathf.Max(0.01f, (float)Math.Round(ing.Count - step, 2));
                if (Math.Abs(next - ing.Count) > 0.0001f)
                {
                    ing.Count = next;
                    ing.CountBuffer = next.ToString("0.##", CultureInfo.InvariantCulture);
                    dirty = true;
                }
            }

            if (ing.CountBuffer == null)
            {
                ing.CountBuffer = Mathf.Max(0.01f, ing.Count).ToString("0.##", CultureInfo.InvariantCulture);
            }

            string cntStr = Widgets.TextField(new Rect(baseX + 30f, y, COUNT_W, 24f), ing.CountBuffer);
            if (cntStr != ing.CountBuffer)
            {
                ing.CountBuffer = cntStr;
                if (TryParseFloat(cntStr, out float nc))
                {
                    float clamped = Mathf.Max(0.01f, nc);
                    if (Math.Abs(clamped - ing.Count) > 0.0001f)
                    {
                        ing.Count = clamped;
                        dirty = true;
                    }
                }
            }

            if (Widgets.ButtonText(new Rect(baseX + 78f, y, SPINNER_W, 24f), "+"))
            {
                float step = ing.Count < 1f ? 0.1f : 1f;
                float next = ing.Count < 1f
                    ? Mathf.Min(1f, (float)Math.Round(ing.Count + step, 2))
                    : (float)Math.Round(ing.Count + step, 2);
                if (Math.Abs(next - ing.Count) > 0.0001f)
                {
                    ing.Count = next;
                    ing.CountBuffer = next.ToString("0.##", CultureInfo.InvariantCulture);
                    dirty = true;
                }
            }
        }

        internal static bool TryParseFloat(string text, out float value)
        {
            return (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                    float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) &&
                   !float.IsNaN(value) &&
                   !float.IsInfinity(value);
        }

        private void ResetToFactory()
        {
            if (_selected == null) return;
            if (RecipesModule.Instance?.IsEnabled != true)
            {
                Messages.Message("MegaMod_Disabled".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (CustomRecipeManager.IsCustomRecipe(_selected.defName))
            {
                Messages.Message("MegaMod_Recipe_CannotResetCustom".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            RecipePatchApplier.ResetToVanilla(_selected);
            RecipesModule.ModSettings.tweaks.RemoveAll(t => t.recipeDefName == _selected.defName);
            RecipesModule.ModSettings.Write();
            RecipeCache.Rebuild();
            RefreshFilter();
            SelectRecipe(_selected);
            Messages.Message("MegaMod_Recipe_ResetSuccess".Translate(_selected.LabelCap), MessageTypeDefOf.PositiveEvent, false);
        }
    }
}
