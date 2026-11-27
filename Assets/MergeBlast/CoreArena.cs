using System.Collections.Generic;
using TMPro;
using UnityEngine;
using DG.Tweening;

namespace MergeBlast
{
    public sealed partial class CoreArena : MonoBehaviour
    {
        [SerializeField] private Texture2D cannonSheet;
        [SerializeField, Min(2f)] private float width = 5.6f;
        [SerializeField, Min(3f)] private float height = 9f;
        [SerializeField, Min(1)] private int damage = 1;
        [SerializeField, Min(0.1f)] private float shotsPerSecond = 4f;
        [SerializeField, Min(0.1f)] private float projectileSpeed = 12f;
        [SerializeField, Min(1)] private int projectilesPerShot = 1;
        [SerializeField, Min(0.1f)] private float spawnInterval = 2.5f;
        [SerializeField, Min(0.1f)] private float diameter = 0.88f;
        [SerializeField, Range(0.1f, 1f)] private float ballGravityScale = 0.45f;
        [SerializeField, Range(0.25f, 1f)] private float ballSpeed = 0.78f;
        [SerializeField, Range(0.05f, 0.75f)] private float bounceHeight = 0.58f;

        private readonly Stack<CoreProjectile> projectilePool = new();
        private Camera arenaCamera;
        private Transform run;
        private Transform poolRoot;
        private Sprite square;
        private Sprite circle;
        private Sprite gem;
        private readonly Sprite[] shellPieces = new Sprite[4];
        private Sprite crackPattern;
        private Sprite rewardCoin;
        private Sprite cannonBody;
        private Sprite leftWheelSprite;
        private Sprite rightWheelSprite;
        private Transform backdrop;
        private float backdropAspect;
        private ParticleSystem sparks;
        private TMP_FontAsset font;
        private Font displayFont;
        private Collider2D floor;
        private BoxCollider2D leftWall;
        private BoxCollider2D rightWall;
        private Cannon cannon;
        private float nextSpawn;
        private const float MatchSeconds = 75f;
        private const int MaxPlayerHealth = 3;
        private int playerHealth;
        private float protectedUntil;
        private float defeatAt;
        private readonly List<CoreBall> balls = new();
        private readonly List<(CoreBall first, CoreBall second)> merges = new();
        private enum ScreenState { Start, Battle, Results }
        private ScreenState screen;
        private float startedAt;
        private float survived;
        private float displayedCoins;
        private int bank;
        private int winnings;
        private int visibleBankBeforeReward;
        private int mergeCount;
        private int formation;
        private bool victory;
        private bool fireRateUpgraded;
        private bool damageUpgraded;
        private const int DamageBonus = 1;

        private float Elapsed => Time.time - startedAt;

        public bool Running => screen == ScreenState.Battle && defeatAt == 0f;
        public bool DemoRunning => screen == ScreenState.Start;
        public bool CombatActive => Running || DemoRunning;
        public float PlayerProtectionRemaining => Running ? Mathf.Max(0f, protectedUntil - Time.time) : 0f;
        private float VisibleTop => arenaCamera.transform.position.y + arenaCamera.orthographicSize;
        public float ProjectileLimit => VisibleTop + 1f;

        private AudioSource soundSource;
        private AudioClip shotSound, hitSound, breakSound, mergeSound, damageSound;
        private AudioClip clickSound, upgradeSound, victorySound, defeatSound;
        private float nextImpactSoundAt;

        private void CreateSoundEffects()
        {
            soundSource = gameObject.AddComponent<AudioSource>();
            soundSource.playOnAwake = false;
            soundSource.volume = 0.55f;
            shotSound = CreateSound("Shot", 0.055f, 740f, 240f, 0.16f);
            hitSound = CreateSound("Hit", 0.045f, 390f, 180f, 0.20f);
            breakSound = CreateSound("Break", 0.11f, 510f, 110f, 0.24f);
            mergeSound = CreateSound("Merge", 0.21f, 185f, 660f, 0.34f);
            damageSound = CreateSound("Damage", 0.18f, 230f, 75f, 0.36f);
            clickSound = CreateSound("Click", 0.065f, 620f, 920f, 0.20f);
            upgradeSound = CreateSound("Upgrade", 0.22f, 520f, 1040f, 0.28f);
            victorySound = CreateSound("Victory", 0.36f, 440f, 880f, 0.32f);
            defeatSound = CreateSound("Defeat", 0.31f, 330f, 130f, 0.27f);
        }

        private AudioClip CreateSound(string clipName, float duration, float startHz, float endHz, float gain)
        {
            const int sampleRate = 24000;
            var samples = new float[Mathf.RoundToInt(duration * sampleRate)];
            float phase = 0f;
            for (int index = 0; index < samples.Length; index++)
            {
                float time = (float)index / sampleRate;
                float progress = (float)index / (samples.Length - 1);
                phase += 2f * Mathf.PI * Mathf.Lerp(startHz, endHz, progress) / sampleRate;
                float attack = Mathf.Clamp01(time / 0.004f);
                float decay = (1f - progress) * (1f - progress);
                float tone = 0.8f * Mathf.Sin(phase) + 0.2f * Mathf.Sin(phase * 2f);
                samples[index] = tone * attack * decay * gain;
            }

            var clip = AudioClip.Create(clipName, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void Awake()
        {
            CreateSoundEffects();
            Application.targetFrameRate = 60;
            arenaCamera = Camera.main;
            arenaCamera.orthographic = true;
            arenaCamera.transform.SetPositionAndRotation(new Vector3(0f, height / 2f, -10f), Quaternion.identity);
            arenaCamera.clearFlags = CameraClearFlags.SolidColor;
            arenaCamera.backgroundColor = new Color32(65, 190, 242, 255);

            square = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width,
                Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f), Texture2D.whiteTexture.width);
            circle = CreateDisc(false);
            gem = CreateDisc(true);
            for (int index = 0; index < shellPieces.Length; index++)
                shellPieces[index] = CreateDisc(true, index);
            crackPattern = CreateCrackPattern();
            heartIcon = CreateHeartIcon(true);
            emptyHeartIcon = CreateHeartIcon(false);
            var coinTexture = CreateCoinIcon();
            rewardCoin = Sprite.Create(coinTexture, new Rect(0, 0, coinTexture.width, coinTexture.height),
                new Vector2(0.5f, 0.5f), coinTexture.width, 0, SpriteMeshType.FullRect);
            LoadCannonSprites();
            var landscape = Resources.Load<Texture2D>("MergeBlast/AlpineArena");
            if (landscape != null)
            {
                var landscapeSprite = Sprite.Create(landscape, new Rect(0, 0, landscape.width, landscape.height),
                    new Vector2(0.5f, 0.5f), landscape.height, 0, SpriteMeshType.FullRect);
                var background = Visual(transform, landscapeSprite, Vector2.zero, Vector2.one, Color.white);
                background.sortingOrder = -20;
                backdrop = background.transform;
            }
            displayFont = Resources.Load<Font>("MergeBlast/LilitaOne-Regular");
            if (displayFont != null)
                font = TMP_FontAsset.CreateFontAsset(displayFont);
            if (font == null)
                font = TMP_Settings.defaultFontAsset;
            if (font == null)
                font = TMP_FontAsset.CreateFontAsset(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

            CreateImpactSparks();
            poolRoot = new GameObject("Projectile pool").transform;
            poolRoot.SetParent(transform);
            floor = Boundary("Floor", new Vector2(0f, -0.1f), new Vector2(width, 0.2f));
            leftWall = Boundary("Left wall", new Vector2(-width / 2f - 0.1f, height),
                new Vector2(0.2f, height * 2f));
            rightWall = Boundary("Right wall", new Vector2(width / 2f + 0.1f, height),
                new Vector2(0.2f, height * 2f));
            LayoutBackdrop();
            CreateRun(true);
        }

        private void Update()
        {
            LayoutBackdrop();
            if (DemoRunning)
            {
                displayedCoins = Mathf.MoveTowards(displayedCoins, bank, Time.unscaledDeltaTime * 32f);
                CheckMenuInput();
                if (!DemoRunning)
                    return;

                ResolveMerges();
                if (balls.Count < 10 && Time.time >= nextSpawn)
                    SpawnFormation();
                return;
            }
            if (defeatAt > 0f)
            {
                if (Time.unscaledTime >= defeatAt)
                    EndRun(false);
                return;
            }
            if (!Running)
            {
                displayedCoins = Mathf.MoveTowards(displayedCoins, bank, Time.unscaledDeltaTime * 32f);
                CheckMenuInput();
                return;
            }

            battleCoinDisplay = Mathf.MoveTowards(battleCoinDisplay, winnings, Time.unscaledDeltaTime * 28f);
            ResolveMerges();
            if (Elapsed >= MatchSeconds)
            {
                EndRun(true);
                return;
            }
            if (Time.time >= nextSpawn)
                SpawnFormation();
        }

        private void SpawnFormation()
        {
            float elapsed = DemoRunning ? 0f : Elapsed;
            int value = elapsed < 19f ? 2 : elapsed < 47f ? 4 : 8;
            float pace = elapsed < 19f ? 1.6f : elapsed < 47f ? 1.25f : 0.95f;
            float ceiling = VisibleTop + 0.8f;
            if (formation++ % 2 == 0)
            {
                // A converging pair gives the player a readable opportunity to leave the targets alone.
                float center = Random.Range(-0.25f, 0.25f);
                SpawnBall(value, new Vector2(center - 1.9f, ceiling), new Vector2(2.45f, -3.2f) * ballSpeed);
                SpawnBall(value, new Vector2(center + 1.9f, ceiling), new Vector2(-2.45f, -3.2f) * ballSpeed);
                if (elapsed > 9f)
                    SpawnBall(Mathf.Max(2, value / 2), new Vector2(center - 0.4f, ceiling + 0.82f),
                        new Vector2(1.4f, -2.5f) * ballSpeed);
                nextSpawn = Time.time + spawnInterval * pace;
            }
            else
            {
                float direction = Random.value < 0.5f ? -1f : 1f;
                SpawnBall(value, new Vector2(direction * 1.85f, ceiling), new Vector2(-direction * 2.9f, -1.3f) * ballSpeed);
                nextSpawn = Time.time + spawnInterval * pace * 0.75f;
            }
        }

        private void StartRun()
        {
            CreateRun(false);
        }

        private void ReturnHome()
        {
            screen = ScreenState.Start;
            CreateRun(true);
        }

        private void CreateRun(bool demo)
        {
            if (run != null)
            {
                run.gameObject.SetActive(false);
                Destroy(run.gameObject);
                foreach (var projectile in poolRoot.GetComponentsInChildren<CoreProjectile>())
                    projectile.Return();
                sparks.Clear();
            }
            balls.Clear();
            merges.Clear();
            winnings = 0;
            mergeCount = 0;
            formation = 0;
            playerHealth = MaxPlayerHealth;
            protectedUntil = 0f;
            defeatAt = 0f;
            battleCoinDisplay = 0f;
            coinChangeAt = float.NegativeInfinity;
            for (int i = 0; i < MaxPlayerHealth; i++)
                heartChangedAt[i] = Time.unscaledTime + i * 0.075f;
            startedAt = Time.time;
            if (!demo)
                screen = ScreenState.Battle;
            run = new GameObject("Run").transform;
            run.SetParent(transform);
            var player = new GameObject("Cannon");
            player.transform.SetParent(run);
            player.transform.position = new Vector3(0f, 0.32f);
            var body = player.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            var hitbox = player.AddComponent<BoxCollider2D>();
            hitbox.size = new Vector2(0.43f, 0.35f);
            hitbox.offset = new Vector2(0f, -0.06f);
            hitbox.isTrigger = true;
            var leftWheelVisual = Visual(player.transform, leftWheelSprite, new Vector2(-0.22f, -0.17f), Vector2.one * 0.29f, Color.white);
            var rightWheelVisual = Visual(player.transform, rightWheelSprite, new Vector2(0.22f, -0.17f), Vector2.one * 0.29f, Color.white);
            var bodyVisual = Visual(player.transform, cannonBody, new Vector2(0f, 0.07f), Vector2.one * 0.72f, Color.white);
            bodyVisual.sortingOrder = 1;
            var muzzleFlash = Visual(player.transform, gem, new Vector2(0f, 0.36f), new Vector2(0.22f, 0.35f),
                new Color32(255, 224, 81, 255));
            muzzleFlash.sortingOrder = 4;
            muzzleFlash.enabled = false;
            cannon = player.AddComponent<Cannon>();
            cannon.Initialize(this, arenaCamera, body, width / 2f - 0.36f, shotsPerSecond * (fireRateUpgraded ? 1.35f : 1f),
                leftWheelVisual, rightWheelVisual, bodyVisual, muzzleFlash);
            nextSpawn = Time.time + 0.15f;
        }

        private CoreBall SpawnBall(int value, Vector2 position, Vector2 velocity)
        {
            int tier = Mathf.RoundToInt(Mathf.Log(value, 2f)) - 1;
            float size = Mathf.Min(diameter + tier * 0.17f, width * 0.29f);
            float limit = (width - size) / 2f;
            var ball = new GameObject($"Ball {value}");
            ball.transform.SetParent(run);
            ball.transform.position = new Vector2(Mathf.Clamp(position.x, -limit, limit), Mathf.Max(size * 0.5f + 0.02f, position.y));
            var body = ball.AddComponent<Rigidbody2D>();
            body.gravityScale = ballGravityScale * ballSpeed * ballSpeed;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            ball.AddComponent<CircleCollider2D>().radius = size / 2f;
            Color color = value switch
            {
                2 => new Color32(255, 92, 55, 255),
                4 => new Color32(26, 172, 110, 255),
                8 => new Color32(17, 151, 235, 255),
                _ => new Color32(151, 76, 227, 255)
            };
            var disc = Visual(ball.transform, gem, Vector2.zero, Vector2.one * size, color);
            var cracks = Visual(disc.transform, crackPattern, Vector2.zero, Vector2.one, Color.clear);
            cracks.sortingOrder = 1;
            var healthNumber = Label(ball.transform, value.ToString(), Vector2.zero, size * 2.8f, Color.white);
            healthNumber.rectTransform.sizeDelta = Vector2.one * (size * 0.82f);
            healthNumber.textWrappingMode = TextWrappingModes.NoWrap;
            healthNumber.fontSizeMin = size * 0.8f;
            healthNumber.fontSizeMax = size * 2.8f;
            healthNumber.enableAutoSizing = true;
            var result = ball.AddComponent<CoreBall>();
            result.Initialize(this, body, floor, leftWall, rightWall, disc, cracks, healthNumber,
                height * Mathf.Min(0.75f, bounceHeight + Mathf.Min(tier, 4) * 0.045f), value);
            body.linearVelocity = velocity;
            balls.Add(result);
            return result;
        }

        public void Fire(Vector2 muzzle)
        {
            if (Running)
                soundSource.PlayOneShot(shotSound);
            for (int index = 0; index < projectilesPerShot; index++)
            {
                var projectile = projectilePool.Count > 0 ? projectilePool.Pop() : CreateProjectile();
                float offset = (index - (projectilesPerShot - 1) / 2f) * 0.13f;
                float x = Mathf.Clamp(muzzle.x + offset, -width / 2f + 0.08f, width / 2f - 0.08f);
                projectile.Launch(new Vector2(x, muzzle.y), projectileSpeed, damage + (damageUpgraded ? DamageBonus : 0));
            }
        }

        private CoreProjectile CreateProjectile()
        {
            var obj = new GameObject("Projectile");
            obj.SetActive(false);
            obj.transform.SetParent(poolRoot);
            var body = obj.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            var collider = obj.AddComponent<CircleCollider2D>();
            collider.radius = 0.075f;
            collider.isTrigger = true;
            Visual(obj.transform, circle, new Vector2(0f, -0.12f), new Vector2(0.088f, 0.29f), new Color32(255, 151, 35, 105));
            Visual(obj.transform, circle, new Vector2(0f, -0.022f), new Vector2(0.16f, 0.30f), new Color32(255, 177, 27, 255)).sortingOrder = 1;
            Visual(obj.transform, circle, new Vector2(0f, 0.012f), new Vector2(0.095f, 0.22f), new Color32(255, 245, 155, 255)).sortingOrder = 2;
            var projectile = obj.AddComponent<CoreProjectile>();
            projectile.Initialize(this, body);
            return projectile;
        }

        public void Recycle(CoreProjectile projectile) => projectilePool.Push(projectile);

        public void HitPlayer(CoreBall ball)
        {
            if (DemoRunning)
            {
                ball.ShatterAgainstPlayer();
                return;
            }

            if (!Running || !ball.Alive)
                return;

            ball.ShatterAgainstPlayer();
            if (PlayerProtectionRemaining > 0f)
                return;

            playerHealth--;
            soundSource.PlayOneShot(damageSound);
            heartChangedAt[playerHealth] = Time.unscaledTime;
            protectedUntil = Time.time + 0.65f;
            if (playerHealth == 0)
            {
                survived = Mathf.Min(MatchSeconds, Elapsed);
                defeatAt = Time.unscaledTime + 0.33f;
            }
        }

        private void EndRun(bool won)
        {
            if (screen != ScreenState.Battle)
                return;

            victory = won;
            soundSource.PlayOneShot(won ? victorySound : defeatSound);
            if (defeatAt == 0f)
                survived = Mathf.Min(MatchSeconds, Elapsed);
            defeatAt = 0f;
            if (won)
                winnings += 8;
            visibleBankBeforeReward = bank;
            displayedCoins = bank;
            bank += winnings;
            screen = ScreenState.Results;
            cannon.enabled = false;
            run.gameObject.SetActive(false);
            foreach (var projectile in poolRoot.GetComponentsInChildren<CoreProjectile>())
                projectile.Return();
        }

        public void QueueMerge(CoreBall first, CoreBall second)
        {
            if (CombatActive && first.Alive && second.Alive)
                merges.Add((first, second));
        }

        public void BallRemoved(CoreBall ball, bool rewarded)
        {
            balls.Remove(ball);
            if (rewarded && Running)
            {
                soundSource.PlayOneShot(breakSound);
                AwardCoins(CoinsForHealth(ball.MaxHealth), ball.Position);
            }
        }

        private static int CoinsForHealth(int health) => Mathf.CeilToInt(health / 4f);

        private void AwardCoins(int amount, Vector2 position)
        {
            winnings += amount;
            coinChangeAt = Time.unscaledTime;
            position.x = Mathf.Clamp(position.x, -width * 0.5f + 0.40f, width * 0.5f - 0.58f);
            position.y = Mathf.Min(position.y + 0.3f, VisibleTop - 1.15f);
            var popup = Label(transform, $"+{amount}", position, 3.5f, Color.white);
            popup.GetComponent<MeshRenderer>().sortingOrder = 10;
            float halfTextWidth = popup.GetPreferredValues(popup.text).x * 0.5f;
            var coin = Visual(popup.transform, rewardCoin, new Vector2(halfTextWidth + 0.19f, 0.01f), Vector2.one * 0.32f, Color.white);
            coin.sortingOrder = 10;
            var shadow = Label(popup.transform, popup.text, new Vector2(0.035f, -0.052f), popup.fontSize,
                new Color32(34, 17, 55, 255));
            shadow.GetComponent<MeshRenderer>().sortingOrder = 9;
            popup.transform.localScale = new Vector3(0.55f, 0.42f, 1f);
            popup.transform.localRotation = Quaternion.Euler(0f, 0f, -9f);
            coin.transform.localScale = new Vector3(0.065f, 0.32f, 1f);
            var animation = DOTween.Sequence().SetLink(popup.gameObject)
                .Append(popup.transform.DOScale(new Vector3(1.21f, 1.30f, 1f), 0.115f).SetEase(Ease.OutCubic))
                .Append(popup.transform.DOScale(new Vector3(1.06f, 0.94f, 1f), 0.085f))
                .Append(popup.transform.DOScale(1f, 0.12f).SetEase(Ease.OutBack))
                .Insert(0f, popup.transform.DOLocalRotate(Vector3.zero, 0.32f).SetEase(Ease.OutBack))
                .Insert(0.035f, coin.transform.DOScaleX(0.32f, 0.25f).SetEase(Ease.OutBack))
                .Insert(0f, popup.transform.DOLocalMoveY(position.y + 0.80f, 1.55f).SetEase(Ease.OutQuad))
                .Insert(1.05f, DOTween.To(() => popup.alpha, alpha =>
                {
                    popup.alpha = shadow.alpha = alpha;
                    coin.color = new Color(1f, 1f, 1f, alpha);
                }, 0f, 0.50f))
                .OnComplete(() => Destroy(popup.gameObject));

            for (int index = 0; index < 4; index++)
            {
                float angle = (30f + index * 93f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var glint = Visual(popup.transform, square, direction * 0.22f, new Vector2(0.045f, 0.075f),
                    index % 2 == 0 ? new Color32(255, 218, 65, 255) : new Color32(255, 249, 192, 255));
                glint.sortingOrder = 11;
                glint.transform.localRotation = Quaternion.Euler(0f, 0f, index * 19f + 38f);
                animation.Insert(0.05f, glint.transform.DOLocalMove(direction * 0.57f, 0.25f).SetEase(Ease.OutCubic));
                animation.Insert(0.10f, glint.transform.DOScale(Vector3.zero, 0.21f));
            }
        }

        private void ResolveMerges()
        {
            foreach (var (first, second) in merges)
            {
                if (first == null || second == null || !first.Alive || !second.Alive)
                    continue;

                Vector2 position = (first.Position + second.Position) * 0.5f;
                Vector2 velocity = (first.Velocity + second.Velocity) * 0.5f;
                int mergeReward = CoinsForHealth(Mathf.Min(first.Health, second.Health));
                int value = first.Health + second.Health;
                AnimateMergeTrace(first, position);
                AnimateMergeTrace(second, position);
                first.Consume();
                second.Consume();
                float minimumDrift = 1.55f * ballSpeed;
                if (Mathf.Abs(velocity.x) < minimumDrift)
                    velocity.x = mergeCount % 2 == 0 ? minimumDrift : -minimumDrift;
                var merged = SpawnBall(value, position, new Vector2(velocity.x, Mathf.Max(2.2f * ballSpeed, velocity.y)));
                merged.AnimateMerge();
                if (Running)
                {
                    soundSource.PlayOneShot(mergeSound);
                    AwardCoins(mergeReward, position);
                }
                mergeCount++;
                const float radius = 1.65f;
                ShowShockwave(position, radius);
                for (int index = balls.Count - 1; index >= 0; index--)
                {
                    var neighbor = balls[index];
                    if (neighbor != merged && (neighbor.Position - position).sqrMagnitude <= radius * radius)
                        neighbor.Hit(value / 2);
                }
            }
            merges.Clear();
        }

        private void AnimateMergeTrace(CoreBall source, Vector2 destination)
        {
            var shell = source.Shell;
            Color tint = Color.Lerp(shell.color, Color.white, 0.35f);
            tint.a = 0.65f;
            var trace = Visual(DemoRunning ? run : transform, shell.sprite, source.Position, shell.transform.localScale, tint);
            trace.transform.localRotation = shell.transform.localRotation;
            trace.sortingOrder = 1;
            DOTween.Sequence().SetLink(trace.gameObject)
                .Join(trace.transform.DOLocalMove(destination, 0.13f).SetEase(Ease.InQuad))
                .Join(trace.transform.DOScale(Vector3.zero, 0.13f).SetEase(Ease.InQuad))
                .OnComplete(() => Destroy(trace.gameObject));
        }

        private void ShowShockwave(Vector2 position, float radius)
        {
            ShowImpact(position, true);
            var outer = Visual(DemoRunning ? run : transform, circle, position, Vector2.one * 0.16f, new Color32(255, 229, 76, 165));
            outer.sortingOrder = 7;
            DOTween.Sequence().SetLink(outer.gameObject)
                .Join(outer.transform.DOScale(new Vector3(radius * 2f, radius * 2f, 1f), 0.25f).SetEase(Ease.OutCubic))
                .Join(DOTween.To(() => outer.color, color => outer.color = color,
                    new Color32(255, 229, 76, 0), 0.25f))
                .OnComplete(() => Destroy(outer.gameObject));
        }

        private BoxCollider2D Boundary(string objectName, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(objectName);
            obj.transform.SetParent(transform);
            obj.transform.position = position;
            var collider = obj.AddComponent<BoxCollider2D>();
            collider.size = size;
            return collider;
        }

        private static SpriteRenderer Visual(Transform parent, Sprite sprite, Vector2 position, Vector2 size, Color color)
        {
            var obj = new GameObject("Visual");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            return renderer;
        }

        private TextMeshPro Label(Transform parent, string value, Vector2 position, float fontSize, Color color)
        {
            var obj = new GameObject("Number");
            obj.SetActive(false);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            var label = obj.AddComponent<TextMeshPro>();
            label.font = font;
            label.text = value;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(2f, 1f);
            label.GetComponent<MeshRenderer>().sortingOrder = 2;
            obj.SetActive(true);
            return label;
        }

        private void LayoutBackdrop()
        {
            float aspect = arenaCamera.aspect;
            if (Mathf.Approximately(backdropAspect, aspect))
                return;

            backdropAspect = aspect;
            float halfHeight = Mathf.Max(height * 0.53f, (width + 0.5f) / (2f * aspect));
            arenaCamera.orthographicSize = halfHeight;
            float wallHeight = Mathf.Max(height * 2f, VisibleTop + 2f);
            var wallSize = new Vector2(0.2f, wallHeight);
            var wallOffset = new Vector2(0f, wallHeight / 2f - height);
            leftWall.size = rightWall.size = wallSize;
            leftWall.offset = rightWall.offset = wallOffset;
            if (backdrop == null)
                return;

            const float turfLine = 0.07f;
            float visibleTop = height * 0.5f + halfHeight;
            float visibleBelowFloor = halfHeight - height * 0.5f;
            float imageHeight = Mathf.Max(visibleTop / (1f - turfLine), visibleBelowFloor / turfLine);
            var sprite = backdrop.GetComponent<SpriteRenderer>().sprite;
            float imageWidth = Mathf.Max(imageHeight, 2f * halfHeight * aspect / sprite.bounds.size.x);
            backdrop.localScale = new Vector3(imageWidth, imageHeight, 1f);
            backdrop.localPosition = new Vector3(0f, (0.5f - turfLine) * imageHeight);
        }

        private void CreateImpactSparks()
        {
            var obj = new GameObject("Impact sparks");
            obj.transform.SetParent(transform, false);
            sparks = obj.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.material = new Material(Shader.Find("Sprites/Default"));
            renderer.sortingOrder = 8;
            sparks.Play();
        }

        public void ShowImpact(Vector3 position, bool destroyed)
        {
            if (Running && Time.unscaledTime >= nextImpactSoundAt)
            {
                soundSource.PlayOneShot(hitSound);
                nextImpactSoundAt = Time.unscaledTime + 0.045f;
            }

            int count = destroyed ? 12 : 5;
            for (int i = 0; i < count; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                var spark = new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * Random.Range(1.1f, 3.4f),
                    startColor = i % 2 == 0 ? new Color32(255, 242, 128, 255) : new Color32(255, 132, 38, 255),
                    startSize = Random.Range(0.035f, destroyed ? 0.12f : 0.075f),
                    startLifetime = Random.Range(0.12f, 0.26f)
                };
                sparks.Emit(spark, 1);
            }
        }

        public void ShowShatter(Vector2 position, Color shellColor, float size, float rotation)
        {
            ShowImpact(position, true);
            for (int i = 0; i < shellPieces.Length; i++)
            {
                float directionAngle = (rotation + i * 90f + 45f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(directionAngle), Mathf.Sin(directionAngle));
                var shard = Visual(DemoRunning ? run : transform, shellPieces[i], position, Vector2.one * size, shellColor);
                shard.sortingOrder = 5;
                shard.transform.localRotation = Quaternion.Euler(0f, 0f, rotation);
                Vector2 destination = position + direction * (size * 0.6f + 0.3f) + Vector2.down * 0.18f;
                DOTween.Sequence().SetLink(shard.gameObject)
                    .Join(shard.transform.DOLocalMove(destination, 0.35f).SetEase(Ease.OutQuad))
                    .Join(shard.transform.DOLocalRotate(new Vector3(0f, 0f, rotation + (i % 2 == 0 ? 55f : -55f)), 0.35f))
                    .Insert(0.10f, DOTween.To(() => shard.color, color => shard.color = color,
                        new Color(shellColor.r, shellColor.g, shellColor.b, 0f), 0.25f))
                    .OnComplete(() => Destroy(shard.gameObject));
            }
        }

        private void LoadCannonSprites()
        {
            var sheet = cannonSheet != null ? cannonSheet : Resources.Load<Texture2D>("MergeBlast/Cannon");
            if (sheet == null)
            {
                Debug.LogWarning("Cannon sprite sheet is unavailable; using fallback art.", this);
                cannonBody = gem;
                leftWheelSprite = rightWheelSprite = circle;
                return;
            }

            cannonBody = SliceCannonSprite(sheet, new Rect(384f, 48f, 768f, 440f), "Cannon body");
            leftWheelSprite = SliceCannonSprite(sheet, new Rect(168f, 546f, 444f, 444f), "Left wheel");
            rightWheelSprite = SliceCannonSprite(sheet, new Rect(922f, 546f, 444f, 444f), "Right wheel");
        }

        private static Sprite SliceCannonSprite(Texture2D sheet, Rect source, string spriteName)
        {
            // The source rectangles use the original image's top-left pixel coordinates.
            const float sourceWidth = 1536f;
            const float sourceHeight = 1024f;
            var rect = new Rect(source.x / sourceWidth * sheet.width, (sourceHeight - source.yMax) / sourceHeight * sheet.height,
                source.width / sourceWidth * sheet.width, source.height / sourceHeight * sheet.height);
            var sprite = Sprite.Create(sheet, rect, new Vector2(0.5f, 0.5f), rect.width, 0, SpriteMeshType.FullRect);
            sprite.name = spriteName;
            return sprite;
        }

        private static Sprite CreateCrackPattern()
        {
            const int size = 64;
            var segments = new (Vector2 start, Vector2 end)[]
            {
                (new(22, 59), new(25, 49)), (new(25, 49), new(19, 43)),
                (new(19, 43), new(23, 36)), (new(25, 49), new(35, 47)),
                (new(35, 47), new(40, 41)), (new(19, 43), new(11, 45)),
                (new(56, 19), new(47, 22)), (new(47, 22), new(42, 16)),
                (new(42, 16), new(34, 18)), (new(47, 22), new(44, 30)),
                (new(42, 16), new(43, 9))
            };
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f);
                float distance = float.PositiveInfinity;
                foreach (var (start, end) in segments)
                {
                    Vector2 edge = end - start;
                    float t = Mathf.Clamp01(Vector2.Dot(point - start, edge) / edge.sqrMagnitude);
                    distance = Mathf.Min(distance, Vector2.Distance(point, start + t * edge));
                }
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1.8f - distance));
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size,
                0, SpriteMeshType.FullRect);
        }

        private static Sprite CreateDisc(bool faceted, int fragment = -1)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var offset = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f);
                if (fragment >= 0)
                {
                    int quadrant = offset.y >= 0f ? (offset.x >= 0f ? 0 : 1) : (offset.x < 0f ? 2 : 3);
                    if (quadrant != fragment)
                        continue;
                }
                float distance = offset.magnitude;
                float shade = 1f;
                if (faceted)
                {
                    float angle = Mathf.Atan2(offset.y, offset.x);
                    float sector = Mathf.PI / 4f;
                    float face = Mathf.Round(angle / sector) * sector;
                    distance *= Mathf.Cos(angle - face) / Mathf.Cos(sector / 2f);
                    float light = Mathf.Cos(face - Mathf.PI * 0.7f);
                    shade = distance > size * 0.42f ? 0.43f : distance > size * 0.3f ? 0.79f + light * 0.16f : 1f;
                }
                pixels[y * size + x] = new Color(shade, shade, shade, Mathf.Clamp01(size / 2f - distance));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
