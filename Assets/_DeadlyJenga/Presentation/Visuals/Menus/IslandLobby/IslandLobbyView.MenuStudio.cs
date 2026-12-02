using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobbyView
    {
        readonly List<Choice> menuStudioChoices = new List<Choice>();
        readonly List<GameObject> menuStudioObjects = new List<GameObject>();
        readonly Dictionary<Choice, Func<bool>> menuStudioVisibility = new Dictionary<Choice, Func<bool>>();
        readonly List<KeyValuePair<Text, string>> menuStudioSummaries = new List<KeyValuePair<Text, string>>();
        MenuStudioDefinition activeMenuStudioDefinition;
        RectTransform menuStudioDetails;
        Choice menuStudioConfirm;
        Func<string> menuStudioOriginalTitle;
        Vector3 menuStudioOriginalPosition, menuStudioOriginalColliderSize, menuStudioOriginalColliderCenter;
        Vector2 menuStudioOriginalSize, menuStudioOriginalLabelSize, menuStudioOriginalLabelPosition;
        int menuStudioOriginalFontSize, menuStudioOriginalMaxFontSize, menuStudioOriginalMinFontSize;
        int menuStudioOriginalSiblingIndex;
        bool menuStudioOriginalBestFit;
        TextAnchor menuStudioOriginalAlignment;
        bool menuStudioDetailsOpen;

        public bool MenuStudioDetailsOpen => menuStudioDetailsOpen;
        public MenuStudioDefinition ActiveMenuStudioDefinition => activeMenuStudioDefinition;

        void LoadMenuStudioDefinition()
        {
            var definition = MenuStudioDefinition.RuntimeOverride;
            if (!definition) definition = Resources.Load<MenuStudioDefinition>("MenuStudio/MapModePilot");
            if (definition && definition.enabledInLobby) ApplyMenuStudioDefinition(definition);
        }

        public bool ApplyMenuStudioDefinition(MenuStudioDefinition definition)
        {
            if (!setupStation || !candySetupContent || lobby == null || session == null) return false;
            if (definition && definition.Validate().Count != 0) return false;
            if (menuStudioConfirm == null)
            {
                menuStudioConfirm = CandyChoice("map-select");
                if (menuStudioConfirm == null || menuStudioConfirm.physical) return false;
                var rect = (RectTransform)menuStudioConfirm.button.transform;
                menuStudioOriginalTitle = menuStudioConfirm.title;
                menuStudioOriginalSiblingIndex = rect.GetSiblingIndex();
                menuStudioOriginalPosition = rect.anchoredPosition3D; menuStudioOriginalSize = rect.sizeDelta;
                menuStudioOriginalColliderSize = menuStudioConfirm.collider.size; menuStudioOriginalColliderCenter = menuStudioConfirm.collider.center;
                menuStudioOriginalLabelPosition = menuStudioConfirm.label.rectTransform.anchoredPosition;
                menuStudioOriginalLabelSize = menuStudioConfirm.label.rectTransform.sizeDelta;
                menuStudioOriginalFontSize = menuStudioConfirm.label.fontSize;
                menuStudioOriginalMaxFontSize = menuStudioConfirm.label.resizeTextMaxSize;
                menuStudioOriginalMinFontSize = menuStudioConfirm.label.resizeTextMinSize;
                menuStudioOriginalBestFit = menuStudioConfirm.label.resizeTextForBestFit;
                menuStudioOriginalAlignment = menuStudioConfirm.label.alignment;
            }
            ClearMenuStudioDefinition();
            if (!definition || !definition.enabledInLobby) return true;

            activeMenuStudioDefinition = definition;
            foreach (var choice in choices) choice.pressedUntil = 0;
            foreach (var choice in choices)
            {
                if (!choice.button || !choice.button.transform.IsChildOf(setupStation)) continue;
                var visible = choice.visible;
                menuStudioVisibility.Add(choice, visible);
                choice.visible = () => !menuStudioDetailsOpen && (visible?.Invoke() != false);
            }

            menuStudioDetails = CandyPanel(candySetupContent, "Menu Studio details page", 0, 0, 1800, 800, CandyInk);
            menuStudioObjects.Add(menuStudioDetails.gameObject);
            var heading = CandyReadout(menuStudioDetails, "Details heading", "MAP DETAILS", 0, 335, 1600, 56, 40);
            heading.color = CandyMint;
            var back = CandyAdd(menuStudioDetails, "studio-details-close", () => "BACK TO MAPS", 0, -315, 420, 90,
                () => SetMenuStudioDetails(false), () => true, () => menuStudioDetailsOpen && setupPage == "maps");
            menuStudioChoices.Add(back);

            foreach (var control in definition.controls.OrderBy(c => c.order))
            {
                if (control.bindingKey == "lobby.map.confirm")
                {
                    MenuStudioRenderer.ApplyLayout((RectTransform)menuStudioConfirm.button.transform, menuStudioConfirm.collider, menuStudioConfirm.label, control);
                    menuStudioConfirm.title = () => control.title;
                    menuStudioConfirm.studioAppearance = MenuStudioRenderer.Attach((RectTransform)menuStudioConfirm.button.transform, menuStudioConfirm.label, control);
                    menuStudioConfirm.button.transform.SetAsLastSibling();
                    continue;
                }
                var parent = control.parentId == "details-actions" ? menuStudioDetails : candySetupContent;
                if (!MenuStudioControlRegistry.TryGet(control.kind, out var type)) continue;
                if (!type.interactive)
                {
                    var card = CandyPanel(parent, control.id, control.position.x, control.position.y, control.size.x, control.size.y, control.normal);
                    var text = Label(card, "", 0, 30, control.size.x - 32, control.size.y - 12);
                    text.name = "Selection summary text";
                    MenuStudioRenderer.ApplyLayout(card, null, text, control);
                    MenuStudioRenderer.Attach(card, text, control);
                    menuStudioSummaries.Add(new KeyValuePair<Text, string>(text, control.title));
                    menuStudioObjects.Add(card.gameObject);
                    if (control.parentId == "map-actions") card.gameObject.SetActive(setupPage == "maps");
                    continue;
                }
                Action action = control.bindingKey == "studio.details.close" ? () => SetMenuStudioDetails(false) : () => SetMenuStudioDetails(true);
                bool detail = control.parentId == "details-actions";
                var added = CandyAdd(parent, control.id, () => control.title, control.position.x, control.position.y,
                    control.size.x, control.size.y, action, () => true,
                    () => setupPage == "maps" && (detail ? menuStudioDetailsOpen : !menuStudioDetailsOpen));
                MenuStudioRenderer.ApplyLayout((RectTransform)added.button.transform, added.collider, added.label, control);
                added.studioAppearance = MenuStudioRenderer.Attach((RectTransform)added.button.transform, added.label, control);
                menuStudioChoices.Add(added); menuStudioObjects.Add(added.button.gameObject);
            }
            menuStudioDetails.gameObject.SetActive(false);
            terminalRequireRelease = true;
            UpdateMenuStudio();
            return true;
        }

        void SetMenuStudioDetails(bool open)
        {
            if (!activeMenuStudioDefinition || setupPage != "maps") return;
            menuStudioDetailsOpen = open;
            terminalRequireRelease = true;
            foreach (var choice in choices) choice.pressedUntil = 0;
            UpdateMenuStudio();
            foreach (var choice in choices)
                if (choice.button) RefreshChoice(choice);
        }

        void UpdateMenuStudio()
        {
            if (!activeMenuStudioDefinition) return;
            if (setupPage != "maps") menuStudioDetailsOpen = false;
            if (menuStudioDetails)
            {
                menuStudioDetails.gameObject.SetActive(menuStudioDetailsOpen && setupPage == "maps");
                if (menuStudioDetailsOpen) menuStudioDetails.SetAsLastSibling();
            }
            string mapId = stagedSelectedMapId ?? Details?.SelectedMapId;
            var option = mapOptions.FirstOrDefault(item => item.id == mapId);
            foreach (var item in menuStudioSummaries)
            {
                if (!item.Key) continue;
                item.Key.text = item.Value + "\n" + (option?.title ?? mapId ?? "No map selected") + "\n" + (option?.description ?? "Preview unavailable.") +
                    "\n\n" + (stagedSelectedMapId == null ? "Current selection" : "Staged only · use Confirm Selection to apply");
                if (!item.Key.transform.IsChildOf(menuStudioDetails)) item.Key.transform.parent.gameObject.SetActive(setupPage == "maps" && !menuStudioDetailsOpen);
            }
        }

        void ClearMenuStudioDefinition()
        {
            menuStudioDetailsOpen = false; activeMenuStudioDefinition = null;
            foreach (var item in menuStudioVisibility) item.Key.visible = item.Value;
            menuStudioVisibility.Clear();
            foreach (var choice in menuStudioChoices) choices.Remove(choice);
            menuStudioChoices.Clear(); menuStudioSummaries.Clear();
            foreach (var go in menuStudioObjects)
            {
                if (!go) continue;
                go.SetActive(false); go.transform.SetParent(null); go.name = "Disposed Menu Studio object"; Destroy(go);
            }
            menuStudioObjects.Clear(); menuStudioDetails = null;
            if (menuStudioConfirm != null)
            {
                var rect = (RectTransform)menuStudioConfirm.button.transform;
                rect.anchoredPosition3D = menuStudioOriginalPosition; rect.sizeDelta = menuStudioOriginalSize;
                rect.SetSiblingIndex(menuStudioOriginalSiblingIndex);
                menuStudioConfirm.collider.size = menuStudioOriginalColliderSize; menuStudioConfirm.collider.center = menuStudioOriginalColliderCenter;
                menuStudioConfirm.title = menuStudioOriginalTitle;
                menuStudioConfirm.label.rectTransform.anchoredPosition = menuStudioOriginalLabelPosition;
                menuStudioConfirm.label.rectTransform.sizeDelta = menuStudioOriginalLabelSize;
                menuStudioConfirm.label.fontSize = menuStudioOriginalFontSize; menuStudioConfirm.label.resizeTextMaxSize = menuStudioOriginalMaxFontSize;
                menuStudioConfirm.label.resizeTextMinSize = menuStudioOriginalMinFontSize;
                menuStudioConfirm.label.resizeTextForBestFit = menuStudioOriginalBestFit;
                menuStudioConfirm.label.alignment = menuStudioOriginalAlignment;
                menuStudioConfirm.studioAppearance = null;
                var appearance = rect.GetComponent<MenuStudioAppearance>();
                if (appearance) appearance.Clear();
                menuStudioConfirm.pressedUntil = 0;
                RefreshChoice(menuStudioConfirm);
                PaintCandyChoice(menuStudioConfirm, false, menuStudioConfirm.button.interactable);
            }
            terminalRequireRelease = true;
        }
    }
}
