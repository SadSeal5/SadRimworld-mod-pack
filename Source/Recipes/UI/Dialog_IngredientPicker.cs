using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.Recipes.UI
{
    public class Dialog_IngredientPicker : Window
    {
        public override Vector2 InitialSize => new Vector2(420f, 560f);

        private Action<ThingDef> _onSelected;
        private string _search = string.Empty;
        private string _prevSearch;
        private Vector2 _scroll = Vector2.zero;
        private readonly List<ThingDef> _matches = new List<ThingDef>();
        private static List<ThingDef> _allItems;

        public Dialog_IngredientPicker(Action<ThingDef> onSelected)
        {
            _onSelected = onSelected;
            doCloseX = true;
            draggable = true;
            closeOnClickedOutside = true;

            if (_allItems == null)
            {
                _allItems = new List<ThingDef>();
                foreach (var td in DefDatabase<ThingDef>.AllDefsListForReading)
                {
                    if (td.category == ThingCategory.Item && !td.isUnfinishedThing)
                        _allItems.Add(td);
                }
                _allItems.Sort((a, b) => string.Compare(a.LabelCap.ToString(), b.LabelCap.ToString(), StringComparison.OrdinalIgnoreCase));
            }
            RebuildMatches();
        }

        private void RebuildMatches()
        {
            _prevSearch = _search;
            _matches.Clear();
            bool hasSearch = !string.IsNullOrEmpty(_search);
            for (int i = 0; i < _allItems.Count; i++)
            {
                if (!hasSearch || _allItems[i].LabelCap.ToString().IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0)
                    _matches.Add(_allItems[i]);
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 30f), "MegaMod_Recipe_PickIngredient".Translate());
            Text.Font = GameFont.Small;

            _search = Widgets.TextField(new Rect(inRect.x, inRect.y + 36f, inRect.width, 28f), _search);
            if (_search != _prevSearch)
            {
                _scroll = Vector2.zero;
                RebuildMatches();
            }

            float listY = inRect.y + 70f;
            float listH = inRect.height - 70f;
            var outRect = new Rect(inRect.x, listY, inRect.width, listH);

            const float rowStep = 28f;
            var viewRect = new Rect(0f, 0f, inRect.width - 16f, _matches.Count * rowStep);
            Widgets.BeginScrollView(outRect, ref _scroll, viewRect);

            float visTop = _scroll.y;
            float visBot = _scroll.y + outRect.height;
            for (int i = 0; i < _matches.Count; i++)
            {
                float y = i * rowStep;
                if (y + rowStep <= visTop || y >= visBot) continue;

                var r = new Rect(0f, y, viewRect.width, 26f);
                if (Mouse.IsOver(r)) Widgets.DrawHighlight(r);

                Widgets.Label(new Rect(8f, y + 2f, viewRect.width - 16f, 26f), _matches[i].LabelCap);
                if (Widgets.ButtonInvisible(r))
                {
                    _onSelected?.Invoke(_matches[i]);
                    Close();
                    break;
                }
            }

            Widgets.EndScrollView();
        }
    }
}
