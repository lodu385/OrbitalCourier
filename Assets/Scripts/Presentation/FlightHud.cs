using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static OrbitalCourier.PixelTheme;

namespace OrbitalCourier
{
    public sealed class FlightHud : IDisposable
    {
        private readonly FlightAudio sounds;
        private readonly Font font;
        private readonly PixelTheme theme;
        private readonly RectTransform canvas, inventory;
        private readonly Text timer, cargo, sector, score, objective, notice, menuTitle, menuBody, actionLabel, menuTag;
        private readonly Image progress, damageFlash;
        private readonly Image[] armorSegments = new Image[Mission.MaxHull], slots = new Image[22];
        private readonly Button[] missionButtons = new Button[MissionDefinition.Count];
        private readonly Text[] missionLabels = new Text[MissionDefinition.Count];
        private readonly Text cargoStat, durationStat, secondaryLabel, hullStatus, hullStat;
        private readonly GameObject menu, flight;
        private readonly Button actionButton, restartButton;
        private readonly RectTransform marker;
        private readonly Text routeHint;
        private MissionPhase? shownPhase;
        private int shownMission = -1, shownCompleted = -1, configuredMission = -1;
        private bool vr;
        private Text labStatus;
        private readonly Text modeLabel;
        private readonly Text flightControls, menuControls;
        private readonly List<Button> buttons = new();
        private readonly InputSystemUIInputModule desktopUi;
        private readonly InputActionAsset desktopActions;
        public bool MenuVisible => menu.activeInHierarchy;

        public Button FindVrButton(Ray ray, out Vector3 point)
        {
            point = ray.GetPoint(2);
            if (!vr || !MenuVisible) return null;
            foreach (var button in buttons)
                if (button.isActiveAndEnabled && button.IsInteractable()
                    && VrUiPointer.Hit(button.GetComponent<RectTransform>(), ray, 3, out var hit))
                { point = hit; return button; }
            return null;
        }

        public void ConfigureVr(Camera camera, Transform cockpit)
        {
            vr = true;
            shownPhase = null;
            modeLabel.text = "VR: QUEST LINK";
            flightControls.text = "ЛЕВЫЙ СТИК: МАНЁВР     ЛЕВЫЙ КУРОК: ОГОНЬ     B: ПАУЗА";
            menuControls.text = "ЛУЧ И КУРОК: ВЫБОР     Y: ЦЕНТР";
            canvas.GetComponent<CanvasScaler>().enabled = false;
            var c = canvas.GetComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace; c.worldCamera = camera; c.pixelPerfect = false;
            canvas.SetParent(cockpit, false);
            canvas.anchorMin = canvas.anchorMax = canvas.pivot = new Vector2(.5f, .5f);
            canvas.sizeDelta = new Vector2(1600, 900);
            canvas.localPosition = new Vector3(0, 0, 1.05f);
            canvas.localRotation = Quaternion.identity;
            canvas.localScale = Vector3.one * .001f;
        }

        public void SetLabStatus(string value)
        {
            if (labStatus == null)
            {
                labStatus = Label(canvas, "", 18, Mint, new Vector2(0, 4), new Vector2(1560, 24));
                BottomCenter(labStatus.rectTransform); labStatus.alignment = TextAnchor.MiddleCenter;
            }
            labStatus.text = value;
        }

        public FlightHud(Transform root, FlightAudio sounds, Action primary, Action secondary, Action quit, Action<int> selectMission)
        {
            this.sounds = sounds;
            font = Resources.Load<Font>("Fonts/Tiny5-Regular");
            if (!font) throw new InvalidOperationException("Pixel UI font is missing: Resources/Fonts/Tiny5-Regular");
            theme = root.gameObject.AddComponent<PixelTheme>(); theme.Initialize();
            var obj = new GameObject("Pixel flight UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            obj.transform.SetParent(root, false);
            var c = obj.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.pixelPerfect = true;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            // На узком экране интерфейс должен помещаться так же, как при соотношении сторон 16:9
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas = obj.GetComponent<RectTransform>();
            var events = new GameObject("UI input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(root, false);
            desktopUi = events.GetComponent<InputSystemUIInputModule>();
            desktopActions = ConfigureDesktopInput(desktopUi);
            flight = Rect(canvas, "Flight HUD", Vector2.zero, Vector2.zero).gameObject;
            Stretch(flight.GetComponent<RectTransform>());

            var health = theme.Box(flight.transform, "Ship status", new Vector2(24, -24), new Vector2(336, 112));
            Label(health, "КОРПУС КОРАБЛЯ", 24, Muted, new Vector2(24, -14), new Vector2(290, 32));
            for (int i = 0; i < armorSegments.Length; i++)
                armorSegments[i] = Picture(health, theme.ArmorPlate, new Vector2(24 + i * 56, -54), new Vector2(48, 40));
            hullStatus = Label(health, "", 28, Mint, new Vector2(204, -56), new Vector2(112, 40));
            var navigation = theme.Box(flight.transform, "Navigation", new Vector2(-480, -24), new Vector2(456, 112));
            navigation.anchorMin = navigation.anchorMax = new Vector2(1, 1);
            sector = Label(navigation, "", 24, Gold, new Vector2(24, -14), new Vector2(420, 32));
            timer = Label(navigation, "15:00", 40, Cream, new Vector2(24, -50), new Vector2(140, 48));
            Label(navigation, "ДО СТАНЦИИ", 24, Muted, new Vector2(176, -63), new Vector2(240, 30));
            var track = Flat(navigation, "Route track", new Vector2(24, -100), new Vector2(408, 4), Ink);
            progress = Flat(track, "Route progress", Vector2.zero, new Vector2(408, 4), Mint).GetComponent<Image>();

            inventory = theme.Box(flight.transform, "Cargo inventory", new Vector2(-424, 156), new Vector2(848, 128));
            inventory.anchorMin = inventory.anchorMax = new Vector2(.5f, 0);
            cargo = Label(inventory, "", 24, Cream, new Vector2(24, -12), new Vector2(350, 32));
            score = Label(inventory, "", 24, Gold, new Vector2(574, -12), new Vector2(250, 32));
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = theme.Box(inventory, "Container " + (i + 1), new Vector2(24 + i * 80, -52), new Vector2(72, 60));
                slots[i] = Picture(slot, theme.Crate, new Vector2(20, -14), new Vector2(32, 32));
            }
            objective = Label(flight.transform, "", 24, Cream, new Vector2(0, 202), new Vector2(1200, 36));
            BottomCenter(objective.rectTransform); objective.alignment = TextAnchor.MiddleCenter;
            flightControls = Label(flight.transform, "WASD, СТРЕЛКИ: МАНЁВР      ПКМ: ОБЗОР      ESC: ПАУЗА", 20, Muted, new Vector2(0, 25), new Vector2(1400, 28));
            BottomCenter(flightControls.rectTransform); flightControls.alignment = TextAnchor.MiddleCenter;
            notice = Label(flight.transform, "", 28, Gold, new Vector2(0, -160), new Vector2(1250, 45));
            TopCenter(notice.rectTransform); notice.alignment = TextAnchor.MiddleCenter;
            var cross = Label(flight.transform, "+", 28, new Color(.9f, .92f, 1, .5f), Vector2.zero, new Vector2(40, 40));
            Center(cross.rectTransform); cross.alignment = TextAnchor.MiddleCenter;
            marker = Picture(canvas, theme.Crate, Vector2.zero, new Vector2(32, 32)).rectTransform; Center(marker);
            routeHint = Label(canvas, "", 24, Gold, Vector2.zero, new Vector2(360, 36));
            Center(routeHint.rectTransform); routeHint.alignment = TextAnchor.MiddleCenter;
            damageFlash = Flat(canvas, "Damage flash", Vector2.zero, Vector2.zero, Color.clear).GetComponent<Image>();
            Stretch(damageFlash.rectTransform);
            menu = Flat(canvas, "Menu backdrop", Vector2.zero, Vector2.zero, new Color(.035f, .045f, .09f, .94f)).gameObject;
            Stretch(menu.GetComponent<RectTransform>());
            // Неподвижные звёзды на фоне помогают визуально отделить меню от кабины
            var random = new System.Random(41);
            for (int i = 0; i < 55; i++)
            {
                var star = Picture(menu.transform, theme.Star, Vector2.zero, Vector2.one * (i % 5 == 0 ? 16 : 8), new Color(.65f, .73f, .95f, .25f));
                star.rectTransform.anchorMin = star.rectTransform.anchorMax = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            }
            var card = theme.Box(menu.transform, "Flight journal", Vector2.zero, new Vector2(1120, 820)); Center(card);
            menuTag = Label(card, "БОРТОВОЙ ЖУРНАЛ     РЕЙС 07", 24, Muted, new Vector2(48, -32), new Vector2(950, 36));
            Picture(card, theme.Star, new Vector2(1020, -40), new Vector2(28, 28));
            menuTitle = Label(card, "ОРБИТАЛЬНЫЙ КУРЬЕР", 64, Gold, new Vector2(44, -70), new Vector2(1032, 84));
            Flat(card, "Header rule", new Vector2(48, -160), new Vector2(1024, 4), Hex("495b81"));
            for (int i = 0; i < missionButtons.Length; i++)
            {
                int index = i;
                missionButtons[i] = Button(card, "", new Vector2(48 + i * 260, -180), new Vector2(244, 64),
                    () => selectMission(index), false, out missionLabels[i]);
                missionLabels[i].fontSize = 18;
                missionLabels[i].rectTransform.offsetMin = new Vector2(12, 6);
                missionLabels[i].rectTransform.offsetMax = new Vector2(-12, -6);
            }
            menuBody = Label(card, "", 27, Cream, new Vector2(48, -264), new Vector2(600, 284));
            var vista = theme.Box(card, "Route postcard", new Vector2(688, -264), new Vector2(384, 300));
            Picture(vista, theme.Landscape, new Vector2(12, -12), new Vector2(360, 252));
            var caption = Label(vista, "КУРС НА СТАНЦИЮ «ЗАРЯ»", 20, Muted, new Vector2(12, -266), new Vector2(360, 26));
            caption.alignment = TextAnchor.MiddleCenter;
            cargoStat = Stat(card, 48, theme.Crate, "", "ГРУЗ ДЛЯ ДОСТАВКИ");
            hullStat = Stat(card, 396, theme.ArmorPlate, "", "ПРОЧНОСТЬ ОБШИВКИ");
            durationStat = Stat(card, 744, theme.Star, "", "ДЛИТЕЛЬНОСТЬ МИССИИ");
            actionButton = Button(card, "НАЧАТЬ РЕЙС", new Vector2(48, -668), new Vector2(608, 76), primary, true, out actionLabel);
            restartButton = Button(card, "ЗАНОВО", new Vector2(672, -668), new Vector2(192, 76), secondary, false, out secondaryLabel);
            Button(card, "ВЫХОД", new Vector2(880, -668), new Vector2(192, 76), quit, false, out _);
            menuControls = Label(card, "МАНЁВР: WASD, СТРЕЛКИ, СТИК", 20, Muted, new Vector2(48, -764), new Vector2(680, 28));
            modeLabel = Label(card, "РЕЖИМ МОНИТОРА", 20, Muted, new Vector2(744, -764), new Vector2(328, 28)); modeLabel.alignment = TextAnchor.UpperRight;
            actionButton.Select();
        }

        public void ShowMenu(Mission mission, CampaignProgress campaign)
        {
            bool visible = mission.Phase != MissionPhase.Flying;
            menu.SetActive(visible); flight.SetActive(!visible);
            if (!visible) { shownPhase = mission.Phase; return; }
            var d = mission.Definition;
            if (shownPhase == mission.Phase && shownMission == d.Index && shownCompleted == campaign.CompletedCount) return;
            shownPhase = mission.Phase; shownMission = d.Index; shownCompleted = campaign.CompletedCount;
            bool paused = mission.Phase == MissionPhase.Paused;
            bool ready = mission.Phase == MissionPhase.Ready;
            restartButton.gameObject.SetActive(!ready);
            secondaryLabel.text = mission.Phase == MissionPhase.Delivered ? "ПОВТОР" : "МИССИИ";
            actionButton.GetComponent<RectTransform>().sizeDelta = new Vector2(ready ? 816 : 608, 76);
            for (int i = 0; i < missionButtons.Length; i++)
            {
                var item = MissionDefinition.Get(i);
                bool unlocked = campaign.IsUnlocked(i);
                string status = i < campaign.CompletedCount ? "ПРОЙДЕНА" : unlocked ? "ДОСТУПНА" : "ПОСЛЕ " + i.ToString("00");
                missionLabels[i].text = $"{i + 1:00} {item.Name.ToUpperInvariant()}\n{status}   {item.Duration / 60:0} МИН";
                missionLabels[i].color = i == d.Index ? Gold : unlocked ? Cream : Muted;
                missionButtons[i].interactable = unlocked && !paused;
            }
            int best = campaign.Best(d.Index);
            switch (mission.Phase)
            {
                case MissionPhase.Ready:
                    menuTag.text = $"БОРТОВОЙ ЖУРНАЛ   ПРОЙДЕНО {campaign.CompletedCount} ИЗ {MissionDefinition.Count} МИССИЙ";
                    menuTitle.text = "ОРБИТАЛЬНЫЙ КУРЬЕР";
                    menuBody.text = $"Миссия {d.Index + 1}: {d.Name}\n{d.Briefing}\n\nКорабль летит вперёд сам.\nПервые 25 секунд для тренировки.\nРекорд миссии: {best} очков";
                    actionLabel.text = vr ? "НАЧАТЬ МИССИЮ  [ КУРОК ]" : "НАЧАТЬ МИССИЮ  [ ПРОБЕЛ ]";
                    break;
                case MissionPhase.Paused:
                    menuTag.text = $"МИССИЯ {d.Index + 1:00}   {d.Name.ToUpperInvariant()}   ПАУЗА";
                    menuTitle.text = "ПЕРЕДЫШКА В ПУТИ";
                    menuBody.text = $"Движение и таймер остановлены.\nПродолжим, когда будете готовы.\n\nПосылки: {mission.Cargo} из {mission.TotalCargo}    Корпус: {mission.Hull} из 3\nВ пути: {TimeText(mission.Elapsed)}\nКнопка «Миссии» завершит попытку.\nРекорд миссии: {best} очков";
                    actionLabel.text = vr ? "ПРОДОЛЖИТЬ  [ КУРОК ИЛИ B ]" : "ПРОДОЛЖИТЬ    [ ESC ]";
                    break;
                default:
                    bool won = mission.Phase == MissionPhase.Delivered;
                    bool final = won && d.Index == MissionDefinition.Count - 1;
                    menuTag.text = $"МИССИЯ {d.Index + 1:00}   {d.Name.ToUpperInvariant()}   ИТОГИ";
                    menuTitle.text = final ? "ВСЕ МИССИИ ПРОЙДЕНЫ!" : won ? "ПОСЫЛКИ ДОСТАВЛЕНЫ!" : "ПОПРОБУЕМ ЕЩЁ?";
                    string outcome = final ? "Станция получила все доставки!" : won ? "Доступна миссия " + (d.Index + 2) + ": " + MissionDefinition.Get(d.Index + 1).Name
                        : mission.Hull == 0 ? "Корабль не выдержал столкновений." : $"Не хватило груза: нужно {mission.RequiredCargo} посылок.";
                    menuBody.text = $"{outcome}\n\nПосылки: {mission.Cargo} из {mission.TotalCargo}    Очки: {mission.Score}\nВ пути: {TimeText(mission.Elapsed)}\nКорпус: {mission.Hull} из 3\n\nРекорд миссии: {best} очков";
                    actionLabel.text = vr ? (won ? (final ? "К МИССИЯМ [ КУРОК ]" : "СЛЕДУЮЩАЯ [ КУРОК ]") : "ПОВТОРИТЬ [ КУРОК ]")
                        : won ? (final ? "К МИССИЯМ [ ПРОБЕЛ ]" : "СЛЕДУЮЩАЯ [ ПРОБЕЛ ]") : "ПОВТОРИТЬ    [ R ]";
                    break;
            }
            actionButton.Select();
        }

        private void ConfigureMission(Mission m)
        {
            if (configuredMission == m.Definition.Index) return;
            configuredMission = m.Definition.Index;
            cargoStat.text = $"{m.RequiredCargo} ИЗ {m.TotalCargo}";
            durationStat.text = $"{m.Duration / 60:0} МИН";
            bool twoRows = m.TotalCargo > 14;
            int columns = twoRows ? Mathf.CeilToInt(m.TotalCargo / 2f) : m.TotalCargo;
            float spacing = 800f / columns;
            inventory.sizeDelta = new Vector2(848, twoRows ? 152 : 128);
            inventory.anchoredPosition = new Vector2(-424, twoRows ? 180 : 156);
            objective.rectTransform.anchoredPosition = new Vector2(0, twoRows ? 226 : 202);
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i].transform.parent.GetComponent<RectTransform>();
                slot.gameObject.SetActive(i < m.TotalCargo);
                slot.anchoredPosition = new Vector2(24 + (i % columns) * spacing, -(twoRows ? 44 + (i / columns) * 48 : 52));
                slot.sizeDelta = new Vector2(Mathf.Min(72, spacing - 8), twoRows ? 44 : 60);
                slot.GetComponent<Image>().pixelsPerUnitMultiplier = twoRows ? .5f : .25f;
                float size = twoRows ? 28 : Mathf.Min(32, spacing - 12);
                slots[i].rectTransform.sizeDelta = Vector2.one * size;
                slots[i].rectTransform.anchoredPosition = new Vector2((slot.sizeDelta.x - size) / 2, -(slot.sizeDelta.y - size) / 2);
            }
        }

        public void Update(Mission m, string message, float flash)
        {
            ConfigureMission(m);
            timer.text = TimeText(Math.Ceiling(m.Remaining));
            sector.text = $"М{m.Definition.Index + 1}  {new[] { "ВНЕШНИЙ ПОЯС", "ПОЛЕ АСТЕРОИДОВ", "СТАНЦИЯ «ЗАРЯ»" }[m.Sector]}";
            for (int i = 0; i < armorSegments.Length; i++)
                armorSegments[i].sprite = i < m.Hull ? theme.ArmorPlate : theme.DamagedArmorPlate;
            hullStatus.text = $"{m.Hull} ИЗ {Mission.MaxHull}";
            hullStatus.color = m.Hull <= 1 ? Hex("ef957c") : m.Hull == 2 ? Gold : Mint;
            hullStat.text = $"КОРПУС {m.Hull} ИЗ {Mission.MaxHull}";
            hullStat.color = hullStatus.color;
            for (int i = 0; i < slots.Length; i++) slots[i].color = i < m.Cargo ? Color.white : Hex("515974");
            cargo.text = $"ПОСЫЛКИ  {m.Cargo:00} ИЗ {m.TotalCargo}";
            score.text = $"ОЧКИ  {m.Score:0000}";
            objective.text = m.Cargo >= m.RequiredCargo ? "ГРУЗ СОБРАН!  ДОБЕРИТЕСЬ ДО СТАНЦИИ" : $"СОБЕРИТЕ ХОТЯ БЫ {m.RequiredCargo} ПОСЫЛОК";
            progress.rectTransform.sizeDelta = new Vector2(408 * (float)(m.Elapsed / m.Duration), 4);
            notice.text = message;
            damageFlash.color = new Color(1, .13f, .06f, Mathf.Clamp01(flash) * .24f);
        }

        public void ShowTarget(Camera camera, Vector3? target, float seconds)
        {
            bool visible = target.HasValue && !menu.activeSelf;
            marker.gameObject.SetActive(visible); routeHint.gameObject.SetActive(visible);
            if (!visible) return;
            Vector2 point;
            if (vr)
            {
                var ray = new Ray(camera.transform.position, target.Value - camera.transform.position);
                if (!new Plane(canvas.forward, canvas.position).Raycast(ray, out float distance))
                { marker.gameObject.SetActive(false); routeHint.gameObject.SetActive(false); return; }
                point = canvas.InverseTransformPoint(ray.GetPoint(distance));
            }
            else
            {
                var screen = camera.WorldToScreenPoint(target.Value);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out point);
            }
            var size = canvas.rect.size;
            point.x = Mathf.Clamp(point.x, -size.x * .5f + 180, size.x * .5f - 180);
            point.y = Mathf.Clamp(point.y, -size.y * .5f + 260, size.y * .5f - 230);
            marker.anchoredPosition = point;
            routeHint.rectTransform.anchoredPosition = point + new Vector2(0, -38);
            routeHint.text = "ПОСЫЛКА ЧЕРЕЗ " + Mathf.CeilToInt(seconds) + " с";
        }

        public static string TimeText(double time) => $"{(int)time / 60:00}:{(int)time % 60:00}";

        public static InputActionAsset ConfigureDesktopInput(InputSystemUIInputModule ui)
        {
            ui.AssignDefaultActions();
            // При отключении модуль уничтожает общий набор действий по умолчанию
            // Заранее создаём копию, чтобы при изменении привязок сохранить управление мышью, клавиатурой и геймпадом
            var actions = UnityEngine.Object.Instantiate(ui.actionsAsset);
            ui.actionsAsset = actions;
            ui.enabled = false; actions.Disable();
            foreach (var action in actions)
                for (int i = 0; i < action.bindings.Count; i++)
                    if (action.bindings[i].path?.StartsWith("<XRController>") == true)
                        action.ApplyBindingOverride(i, string.Empty);
            ui.trackedDevicePosition = null; ui.trackedDeviceOrientation = null;
            ui.enabled = true;
            return actions;
        }

        public void Dispose()
        {
            if (desktopUi != null) desktopUi.enabled = false;
            if (desktopActions != null)
            {
                desktopActions.Disable();
                UnityEngine.Object.Destroy(desktopActions);
            }
        }

        private Text Stat(Transform card, int x, Sprite icon, string title, string subtitle)
        {
            var r = theme.Box(card, title, new Vector2(x, -576), new Vector2(328, 72));
            Picture(r, icon, new Vector2(20, -20), new Vector2(32, 32));
            var value = Label(r, title, 30, Gold, new Vector2(68, -6), new Vector2(250, 36));
            Label(r, subtitle, 18, Muted, new Vector2(68, -41), new Vector2(250, 24));
            return value;
        }

        private Text Label(Transform parent, string value, int size, Color color, Vector2 position, Vector2 dimensions)
        {
            var r = Rect(parent, value.Length > 0 ? value : "Label", position, dimensions);
            var text = r.gameObject.AddComponent<Text>(); text.font = font; text.fontSize = size; text.color = color;
            text.text = value; text.raycastTarget = false; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            var shadow = r.gameObject.AddComponent<Shadow>(); shadow.effectColor = Ink; shadow.effectDistance = new Vector2(2, -2);
            return text;
        }

        private Button Button(Transform parent, string title, Vector2 position, Vector2 size, Action action, bool primary, out Text label)
        {
            var r = theme.Box(parent, title, position, size);
            var face = Flat(r, "Button face", new Vector2(12, -12), size - new Vector2(24, 28), primary ? Hex("326b63") : Hex("354467"));
            Stretch(face); face.offsetMin = new Vector2(12, 16); face.offsetMax = new Vector2(-12, -12);
            var bevel = Flat(face, "Top bevel", Vector2.zero, new Vector2(0, 4), primary ? Hex("75bda0") : Edge);
            bevel.anchorMax = Vector2.one;
            r.GetComponent<Image>().raycastTarget = true;
            var button = r.gameObject.AddComponent<MenuButton>();
            button.Highlighted += sounds.MenuHighlight;
            button.onClick.AddListener(sounds.MenuConfirm);
            button.targetGraphic = face.GetComponent<Image>(); button.targetGraphic.raycastTarget = true;
            buttons.Add(button);
            var colors = button.colors; colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.15f); colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.7f, .85f, .85f); colors.fadeDuration = 0;
            button.colors = colors; button.onClick.AddListener(() => action());
            label = Label(r, title, 30, primary ? Cream : Muted, Vector2.zero, size - new Vector2(0, 4)); label.alignment = TextAnchor.MiddleCenter;
            Stretch(label.rectTransform); label.rectTransform.offsetMin = new Vector2(0, 4);
            return button;
        }

        private static RectTransform Flat(Transform parent, string name, Vector2 position, Vector2 size, Color color)
        {
            var r = Rect(parent, name, position, size); var image = r.gameObject.AddComponent<Image>();
            image.color = color; image.raycastTarget = false; return r;
        }
        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        private static void Center(RectTransform r) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; }
        private static void BottomCenter(RectTransform r) { r.anchorMin = r.anchorMax = new Vector2(.5f, 0); r.pivot = new Vector2(.5f, 1); }
        private static void TopCenter(RectTransform r) { r.anchorMin = r.anchorMax = new Vector2(.5f, 1); r.pivot = new Vector2(.5f, 1); }
    }
}
