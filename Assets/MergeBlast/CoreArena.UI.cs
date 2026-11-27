using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MergeBlast
{
    public sealed partial class CoreArena
    {
        private static readonly Color Ink = new Color32(26, 17, 67, 255);
        private static readonly Color Panel = new Color32(49, 29, 112, 255);
        private static readonly Color Gold = new Color32(255, 209, 72, 255);
        private static readonly Color Soft = new Color32(219, 215, 255, 255);
        private static readonly Color Mint = new Color32(128, 245, 205, 255);
        private static readonly Color Rose = new Color32(255, 145, 173, 255);
        private static readonly Color ArcadeOutline = new Color32(11, 17, 37, 255);
        private static readonly Color ArcadeBlue = new Color32(29, 82, 171, 255);
        private ScreenState? renderedScreen;
        private float screenShownAt;
        private Rect primaryButton;
        private Rect secondaryButton;
        private Rect damageButton;
        private Rect fireRateButton;
        private Texture2D heartIcon;
        private Texture2D emptyHeartIcon;
        private readonly float[] heartChangedAt = new float[MaxPlayerHealth];
        private float battleCoinDisplay;
        private float coinChangeAt = float.NegativeInfinity;
        private const int UpgradeCost = 6;

        private void CheckMenuInput()
        {
            if (renderedScreen != screen)
                return;

            var touch = Touchscreen.current;
            var mouse = Mouse.current;
            Vector2 pointer;
            if (touch != null && touch.primaryTouch.press.wasReleasedThisFrame)
                pointer = touch.primaryTouch.position.ReadValue();
            else if (mouse != null && mouse.leftButton.wasReleasedThisFrame)
                pointer = mouse.position.ReadValue();
            else
                return;

            pointer.y = Screen.height - pointer.y;
            if (secondaryButton.Contains(pointer))
            {
                if (screen == ScreenState.Results)
                {
                    ReturnHome();
                    soundSource.PlayOneShot(clickSound);
                }
                return;
            }

            if (screen == ScreenState.Start)
            {
                if (damageButton.Contains(pointer))
                    BuyUpgrade(ref damageUpgraded);
                else if (fireRateButton.Contains(pointer))
                    BuyUpgrade(ref fireRateUpgraded);
            }

            if (primaryButton.Contains(pointer))
            {
                soundSource.PlayOneShot(clickSound);
                StartRun();
            }
        }

        private void BuyUpgrade(ref bool installed)
        {
            if (installed || bank < UpgradeCost)
                return;

            displayedCoins = bank;
            bank -= UpgradeCost;
            installed = true;
            soundSource.PlayOneShot(upgradeSound);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            float unit = Mathf.Min(Screen.width / 400f, Screen.height / 700f);
            var safe = Screen.safeArea;
            float middle = safe.center.x;
            float top = Screen.height - safe.yMax;
            float availableWidth = Mathf.Min(safe.width * 0.92f, 364f * unit);
            if (renderedScreen != screen)
            {
                renderedScreen = screen;
                screenShownAt = Time.unscaledTime;
            }

            if (screen == ScreenState.Battle)
            {
                float rowY = top + 13f * unit;
                int seconds = Mathf.CeilToInt(Mathf.Max(0f, MatchSeconds - Elapsed));
                var timer = new Rect(middle - 42f * unit, rowY, 84f * unit, 39f * unit);
                Color timerColor = seconds <= 10 ? Rose : Gold;
                RoundBox(timer, Ink, 12f * unit);
                Text(timer, $"{seconds / 60}:{seconds % 60:00}", 24f * unit, timerColor);
                var timeTrack = new Rect(timer.x + 12f * unit, timer.yMax - 5f * unit, timer.width - 24f * unit, 2f * unit);
                Box(timeTrack, Panel);
                timeTrack.width *= Mathf.Clamp01((MatchSeconds - Elapsed) / MatchSeconds);
                Box(timeTrack, timerColor);
                DrawHearts(safe.xMin + 11f * unit, rowY, unit);
                float coinPulse = Pulse(Time.unscaledTime - coinChangeAt, 0.33f);
                DrawCoinCount(safe.xMax - 58f * unit, rowY + 18f * unit, unit * (1f + coinPulse * 0.25f),
                    Mathf.RoundToInt(battleCoinDisplay), Color.Lerp(Color.white, Gold, coinPulse));
                if (Elapsed < 6f)
                    Text(new Rect(middle - availableWidth / 2f, rowY + 43f * unit, availableWidth, 28f * unit),
                        "HOLD TO SHOOT  /  DRAG TO DODGE", 15f * unit, Ink);
                return;
            }

            float entrance = 1f - Mathf.Clamp01((Time.unscaledTime - screenShownAt) / 0.24f);
            if (screen == ScreenState.Start)
            {
                DrawHome(safe, top, unit);
                return;
            }

            Box(new Rect(0, 0, Screen.width, Screen.height), new Color32(21, 13, 53, 166));
            float panelHeight = 344f * unit;
            float centerY = top + safe.height * 0.5f;
            var card = new Rect(middle - availableWidth / 2f, centerY - panelHeight / 2f + 17f * unit * entrance * entrance,
                availableWidth, panelHeight);
            RoundBox(new Rect(card.x, card.y + 7f * unit, card.width, card.height), Ink, 22f * unit);
            RoundBox(card, new Color32(106, 80, 168, 255), 22f * unit);
            RoundBox(new Rect(card.x + unit, card.y + unit, card.width - 2f * unit, card.height - 2f * unit), Panel, 21f * unit);
            primaryButton = Item(card, unit, 274f, 50f);
            secondaryButton = default;

            switch (screen)
            {
                case ScreenState.Results:
                    HudText(Item(card, unit, 18f, 52f), victory ? "ARENA CLEARED!" : "RUN OVER", 35f * unit, victory ? Mint : Rose);
                    Text(Item(card, unit, 75f, 31f), $"{Mathf.FloorToInt(survived)}s SURVIVED     {mergeCount} MERGES", 19f * unit, Color.white);
                    int transferred = Mathf.Clamp(Mathf.FloorToInt(displayedCoins) - visibleBankBeforeReward, 0, winnings);
                    RoundBox(Item(card, unit, 113f, 86f), Ink, 14f * unit);
                    Text(Item(card, unit, 116f, 37f), $"+{winnings} COINS", 27f * unit, Gold);
                    Text(Item(card, unit, 153f, 26f), $"{visibleBankBeforeReward + transferred} IN WALLET", 16f * unit, Soft);
                    DrawProgress(Item(card, unit, 185f, 4f), unit, winnings > 0 ? (float)transferred / winnings : 0f);
                    secondaryButton = Item(card, unit, 212f, 46f);
                    Button(secondaryButton, "MAIN MENU", unit, true);
                    Button(primaryButton, "RETRY", unit, false);
                    break;
            }
        }

        private Rect DrawUpgrade(Rect card, float unit, string title, string bonus, bool installed, bool fireRate)
        {
            var paper = new Color32(252, 248, 239, 255);
            bool available = !installed && bank >= UpgradeCost;
            var face = card;
            if (available && IsButtonHeld(card))
                face.y += 2f * unit;
            RoundBox(face, paper, 14f * unit);

            float iconX = face.center.x;
            float iconY = face.y + 18f * unit;
            var icon = new Rect(iconX - 8f * unit, iconY - 8f * unit, 16f * unit, 16f * unit);
            RoundBox(icon, Color.black, 8f * unit);
            if (fireRate)
            {
                RoundBox(new Rect(icon.x + 2f * unit, icon.y + 2f * unit, 12f * unit, 12f * unit), paper, 6f * unit);
                Box(new Rect(iconX - unit, iconY - 4f * unit, 2f * unit, 5f * unit), Color.black);
                Box(new Rect(iconX, iconY - unit, 4f * unit, 2f * unit), Color.black);
            }
            else
            {
                RoundBox(new Rect(icon.x + 3f * unit, icon.y + 3f * unit, 10f * unit, 10f * unit), paper, 5f * unit);
                RoundBox(new Rect(iconX - 2f * unit, iconY - 2f * unit, 4f * unit, 4f * unit), Color.black, 2f * unit);
            }

            Text(new Rect(face.x, face.y + 30f * unit, face.width, 22f * unit), title, 19f * unit, Color.black);
            Text(new Rect(face.x, face.y + 51f * unit, face.width, 18f * unit), bonus, 14f * unit, Color.black);
            var price = new Rect(face.x + 9f * unit, face.y + 74f * unit, face.width - 18f * unit, 24f * unit);
            RoundBox(price, available ? new Color32(222, 237, 216, 255) : new Color32(236, 231, 221, 255), 8f * unit);
            Text(price, installed ? "EQUIPPED" : $"{UpgradeCost} COINS", 14f * unit, Color.black);
            return available ? card : default;
        }

        private void DrawHearts(float left, float rowY, float unit)
        {
            const float spacing = 32f;
            for (int index = 0; index < MaxPlayerHealth; index++)
            {
                float center = left + (15f + index * spacing) * unit;
                float age = Time.unscaledTime - heartChangedAt[index];
                float centerY = rowY + 18f * unit;
                var rest = HeartRect(center, centerY, unit);
                if (index < playerHealth && age >= 0f)
                    GUI.DrawTexture(HeartRect(center, centerY, unit * (1f + Pulse(age, 0.30f) * 0.35f)), heartIcon);
                else
                {
                    GUI.DrawTexture(rest, emptyHeartIcon);
                    if (index >= playerHealth && age >= 0f && age < 0.32f)
                    {
                        float t = age / 0.32f;
                        var previous = GUI.color;
                        GUI.color = new Color(1f, 1f, 1f, 1f - t);
                        GUI.DrawTexture(HeartRect(center, centerY - t * 13f * unit, unit * (1f + 0.55f * t)), heartIcon);
                        GUI.color = previous;
                    }
                }
            }
        }

        private static Rect HeartRect(float x, float y, float unit) =>
            new Rect(x - 15f * unit, y - 15.5f * unit, 30f * unit, 31f * unit);

        private static float Pulse(float age, float duration) =>
            age >= 0f && age < duration ? Mathf.Sin(age / duration * Mathf.PI) : 0f;

        private void DrawCoinCount(float x, float y, float unit, int amount, Color color)
        {
            GUI.DrawTexture(new Rect(x - 39f * unit, y - 13f * unit, 26f * unit, 26f * unit), rewardCoin.texture);
            HudText(new Rect(x - 15f * unit, y - 18f * unit, 55f * unit, 36f * unit), amount.ToString(), 25f * unit, color);
        }

        private void HudText(Rect rect, string label, float pixels, Color color)
        {
            var shadow = rect;
            shadow.y += 2f * pixels / 25f;
            Text(shadow, label, pixels, Ink);
            Text(rect, label, pixels, color);
        }

        private static Texture2D CreateHeartIcon(bool filled)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float px = (2f * (x + 0.5f) / size - 1f) * 1.38f;
                float py = (2f * (y + 0.5f) / size - 1f) * 1.38f - 0.08f;
                float outline = HeartMask(px, py);
                float inside = HeartMask(px / 0.86f, (py - 0.025f) / 0.86f);
                float gradient = Mathf.InverseLerp(-0.72f, 0.92f, py);
                Color fill = filled
                    ? Color.Lerp(new Color32(199, 26, 78, 255), new Color32(255, 98, 127, 255), gradient)
                    : Color.Lerp(new Color32(58, 41, 93, 255), new Color32(133, 104, 169, 255), gradient);
                float glint = 1f - Mathf.Clamp01(new Vector2((px + 0.39f) / 0.22f, (py - 0.55f) / 0.095f).magnitude);
                fill = Color.Lerp(fill, new Color32(255, 238, 249, 255), glint * (filled ? 0.95f : 0.45f));
                Color color = Color.Lerp(new Color32(26, 12, 56, 255), fill, inside);
                color.a = outline;
                pixels[y * size + x] = color;
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static float HeartMask(float x, float y)
        {
            float a = x * x + y * y - 1f;
            float edge = a * a * a - x * x * y * y * y;
            return Mathf.Clamp01(0.5f - edge * 90f);
        }

        private static Texture2D CreateCoinIcon()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2((x + 0.5f - size / 2f) / 21f, (y + 0.5f - size / 2f) / 21f);
                float radius = point.magnitude;
                Color color = new Color32(95, 45, 37, 255);
                if (radius < 0.89f)
                    color = Color.Lerp(new Color32(214, 106, 19, 255), new Color32(255, 245, 140, 255),
                        Mathf.InverseLerp(-0.9f, 0.9f, point.y));
                if (radius < 0.68f)
                    color = new Color32(197, 102, 22, 255);
                if (radius < 0.61f)
                    color = Color.Lerp(new Color32(255, 159, 24, 255), new Color32(255, 220, 78, 255),
                        Mathf.InverseLerp(-0.6f, 0.6f, point.y));
                if (Mathf.Abs(point.x) + Mathf.Abs(point.y) * 0.8f < 0.26f)
                    color = new Color32(255, 247, 163, 255);
                color.a = Mathf.Clamp01((1f - radius) * 32f);
                pixels[y * size + x] = color;
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Rect Item(Rect card, float unit, float y, float height) =>
            new Rect(card.x + 18f * unit, card.y + y * unit, card.width - 36f * unit, height * unit);

        private void DrawHome(Rect safe, float top, float unit)
        {
            unit = Mathf.Min(unit, safe.width / 360f, safe.height / 410f);
            float age = Time.unscaledTime - screenShownAt;
            float x = safe.center.x;
            float bottom = top + safe.height;
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color32(21, 13, 53, 66));

            var wallet = new Rect(safe.xMax - 108f * unit, top + (14f - HomeOffset(age, 0f)) * unit, 94f * unit, 40f * unit);
            RoundBox(wallet, ArcadeOutline, 15f * unit);
            RoundBox(new Rect(wallet.x + 3f * unit, wallet.y + 3f * unit, wallet.width - 6f * unit,
                wallet.height - 6f * unit), ArcadeBlue, 12f * unit);
            DrawCoinCount(wallet.center.x, wallet.center.y, unit * 0.85f, Mathf.RoundToInt(displayedCoins), Gold);

            float logoY = top + (safe.height - 410f * unit) * 0.24f + (59f - HomeOffset(age, 0.06f)) * unit;
            ArcadeText(new Rect(x - 172f * unit, logoY, 344f * unit, 66f * unit), "MERGE BLAST", 49f * unit, unit, Color.white);

            primaryButton = new Rect(x - 144f * unit,
                bottom - (210f - HomeOffset(age, 0.12f) * 0.5f) * unit, 288f * unit, 64f * unit);
            secondaryButton = default;
            ArcadeButton(primaryButton, "PLAY", unit);
            float rowY = bottom - (132f - HomeOffset(age, 0.19f) * 0.5f) * unit;
            float gap = 8f * unit;
            float upgradeWidth = (primaryButton.width - gap) / 2f;
            damageButton = DrawUpgrade(new Rect(primaryButton.x, rowY, upgradeWidth, 106f * unit),
                unit, "DAMAGE", $"+{DamageBonus} PER HIT", damageUpgraded, false);
            fireRateButton = DrawUpgrade(new Rect(primaryButton.x + upgradeWidth + gap, rowY, upgradeWidth, 106f * unit),
                unit, "FIRE RATE", "+35% SHOTS / SEC", fireRateUpgraded, true);
        }

        private static float HomeOffset(float age, float delay)
        {
            float remaining = 1f - Mathf.Clamp01((age - delay) / 0.34f);
            return 24f * remaining * remaining * remaining;
        }

        private void ArcadeButton(Rect rect, string label, float unit)
        {
            if (IsButtonHeld(rect))
                rect.y += 4f * unit;

            ArcadeSurface(rect, unit,
                new Color32(224, 117, 19, 255), new Color32(255, 192, 36, 255), new Color32(255, 222, 99, 255));
            ArcadeText(rect, label, 29f * unit, unit, Color.white);
        }

        private static void ArcadeSurface(Rect rect, float unit, Color bevel, Color face, Color highlight)
        {
            RoundBox(new Rect(rect.x, rect.y + 5f * unit, rect.width, rect.height), ArcadeOutline, 17f * unit);
            RoundBox(rect, ArcadeOutline, 17f * unit);
            var inner = new Rect(rect.x + 3f * unit, rect.y + 3f * unit, rect.width - 6f * unit, rect.height - 6f * unit);
            RoundBox(inner, bevel, 14f * unit);
            inner.height -= 4f * unit;
            RoundBox(inner, face, 14f * unit);
            RoundBox(new Rect(inner.x + 3f * unit, inner.y + 2f * unit, inner.width - 6f * unit, inner.height * 0.38f),
                highlight, 10f * unit);
        }

        private void ArcadeText(Rect rect, string label, float size, float unit, Color color)
        {
            float stroke = 2f * unit;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                var outline = new Rect(rect.x + x * stroke, rect.y + y * stroke + unit, rect.width, rect.height);
                Text(outline, label, size, ArcadeOutline);
            }
            Text(rect, label, size, color);
        }

        private static void DrawProgress(Rect track, float unit, float fraction)
        {
            track.xMin += 13f * unit;
            track.xMax -= 13f * unit;
            Box(track, Panel);
            track.width *= Mathf.Clamp01(fraction);
            Box(track, Gold);
        }

        private static bool IsButtonHeld(Rect rect)
        {
            var touch = Touchscreen.current;
            var mouse = Mouse.current;
            bool touchHeld = touch != null && touch.primaryTouch.press.isPressed;
            Vector2 pointer = touchHeld ? touch.primaryTouch.position.ReadValue() :
                mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            pointer.y = Screen.height - pointer.y;
            return rect.Contains(pointer) && (touchHeld || mouse?.leftButton.isPressed == true);
        }

        private void Button(Rect rect, string label, float unit, bool emphasized)
        {
            RoundBox(new Rect(rect.x, rect.y + 4f * unit, rect.width, rect.height), Ink, 13f * unit);
            if (IsButtonHeld(rect))
                rect.y += 3f * unit;
            RoundBox(rect, emphasized ? Gold : new Color32(86, 58, 165, 255), 13f * unit);
            Text(rect, label, 23f * unit, emphasized ? Ink : Color.white);
        }

        private static void RoundBox(Rect rect, Color color, float radius) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);

        private static void Box(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void Text(Rect rect, string message, float pixels, Color color)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(pixels)),
                font = displayFont
            };
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            GUI.Label(rect, message, style);
        }
    }
}
