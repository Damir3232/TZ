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
        private Rect primaryButton;
        private Rect secondaryButton;
        private Texture2D heartIcon;
        private Texture2D emptyHeartIcon;
        private readonly float[] heartChangedAt = new float[MaxPlayerHealth];
        private float battleCoinDisplay;
        private float coinChangeAt = float.NegativeInfinity;
        private float spentAt = float.NegativeInfinity;
        private const int UpgradeCost = 6;

        private void CheckMenuInput()
        {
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
                    screen = ScreenState.Workshop;
                else if (screen == ScreenState.Workshop && !upgraded && bank >= UpgradeCost)
                {
                    displayedCoins = bank;
                    bank -= UpgradeCost;
                    upgraded = true;
                    spentAt = Time.unscaledTime;
                }
                return;
            }

            if (primaryButton.Contains(pointer))
                StartRun();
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

            if (screen == ScreenState.Battle)
            {
                float rowY = top + 13f * unit;
                int seconds = Mathf.CeilToInt(Mathf.Max(0f, MatchSeconds - Elapsed));
                HudText(new Rect(middle - 43f * unit, rowY, 86f * unit, 36f * unit), $"{seconds / 60}:{seconds % 60:00}", 25f * unit, Color.white);
                DrawHearts(safe.xMin + 11f * unit, rowY, unit);
                float coinPulse = Pulse(Time.unscaledTime - coinChangeAt, 0.33f);
                DrawCoinCount(safe.xMax - 58f * unit, rowY + 18f * unit, unit * (1f + coinPulse * 0.25f),
                    Mathf.RoundToInt(battleCoinDisplay), Color.Lerp(Color.white, Gold, coinPulse));
                if (Elapsed < 6f)
                    Text(new Rect(middle - availableWidth / 2f, rowY + 43f * unit, availableWidth, 28f * unit),
                        "HOLD TO SHOOT  /  DRAG TO DODGE", 15f * unit, Ink);
                return;
            }

            Box(new Rect(0, 0, Screen.width, Screen.height), new Color32(21, 13, 53, 125));
            float panelHeight = 344f * unit;
            var card = new Rect(middle - availableWidth / 2f, Screen.height * 0.48f - panelHeight / 2f, availableWidth, panelHeight);
            Box(new Rect(card.x, card.y + 7f * unit, card.width, card.height), Ink);
            Box(card, Panel);
            Box(new Rect(card.x, card.y, card.width, 5f * unit), Gold);
            primaryButton = Item(card, unit, 274f, 50f);
            secondaryButton = default;

            switch (screen)
            {
                case ScreenState.Start:
                    Text(Item(card, unit, 27f, 62f), "MERGE BLAST", 43f * unit, Gold);
                    Text(Item(card, unit, 101f, 35f), "SURVIVE 75 SECONDS", 23f * unit, Color.white);
                    Text(Item(card, unit, 145f, 55f), "Colliding balls combine their HP.\nMerge them to blast nearby targets.", 17f * unit, Soft);
                    Button(primaryButton, "PLAY", unit, true);
                    break;
                case ScreenState.Results:
                    Text(Item(card, unit, 18f, 52f), victory ? "ARENA CLEARED!" : "RUN OVER", 35f * unit, Gold);
                    Text(Item(card, unit, 78f, 31f), $"{Mathf.FloorToInt(survived)}s SURVIVED     {mergeCount} MERGES", 19f * unit, Color.white);
                    int transferred = Mathf.Clamp(Mathf.FloorToInt(displayedCoins) - visibleBankBeforeReward, 0, winnings);
                    Text(Item(card, unit, 120f, 39f), $"+{winnings} COINS", 28f * unit, Gold);
                    Text(Item(card, unit, 159f, 27f), $"{visibleBankBeforeReward + transferred} IN WALLET", 16f * unit, Soft);
                    secondaryButton = Item(card, unit, 212f, 46f);
                    Button(secondaryButton, "WORKSHOP", unit, true);
                    Button(primaryButton, "RETRY", unit, false);
                    break;
                case ScreenState.Workshop:
                    Text(Item(card, unit, 18f, 53f), "WORKSHOP", 38f * unit, Gold);
                    float sincePurchase = Time.unscaledTime - spentAt;
                    float spendPulse = Pulse(sincePurchase, 0.35f);
                    var spendColor = new Color32(255, 103, 134, 255);
                    DrawCoinCount(card.center.x, card.y + 85f * unit, unit * (1f + spendPulse * 0.2f),
                        Mathf.RoundToInt(displayedCoins), Color.Lerp(Color.white, spendColor, spendPulse));
                    if (sincePurchase < 0.65f)
                    {
                        float progress = sincePurchase / 0.65f;
                        spendColor.a = (byte)Mathf.RoundToInt(255f * (1f - progress));
                        Text(new Rect(card.center.x + 30f * unit, card.y + (68f - 25f * progress) * unit, 55f * unit, 26f * unit),
                            $"-{UpgradeCost}", 20f * unit, spendColor);
                    }
                    Text(Item(card, unit, 119f, 34f), "RAPID FIRE", 25f * unit, Color.white);
                    Text(Item(card, unit, 154f, 32f), "+35% SHOTS PER SECOND", 16f * unit, Soft);
                    if (!upgraded && bank >= UpgradeCost)
                        secondaryButton = Item(card, unit, 205f, 49f);
                    Button(Item(card, unit, 205f, 49f), upgraded ? "EQUIPPED" : bank >= UpgradeCost ? $"UPGRADE  /  {UpgradeCost} COINS" : $"NEED {UpgradeCost} COINS",
                        unit, !upgraded && bank >= UpgradeCost);
                    Button(primaryButton, "BACK TO BATTLE", unit, true);
                    break;
            }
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

        private void Button(Rect rect, string label, float unit, bool emphasized)
        {
            Box(new Rect(rect.x, rect.y + 4f * unit, rect.width, rect.height), Ink);
            Box(rect, emphasized ? Gold : new Color32(86, 58, 165, 255));
            Text(rect, label, 23f * unit, emphasized ? Ink : Color.white);
        }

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
            GUI.Label(rect, message, style);
        }
    }
}
