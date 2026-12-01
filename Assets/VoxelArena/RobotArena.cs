using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace VoxelArena
{
    // Read the stick after the EventSystem has dispatched this frame's pointer events.
    [DefaultExecutionOrder(100)]
    public sealed class RobotArena : MonoBehaviour
    {
        private enum State { Menu, Playing, Victory, Defeat }

        private sealed class Opponent
        {
            public VoxelRobot Robot;
            public Transform Blade;
            public float BladeAngle;
            public float NextClashAt;
            public bool Defeated;
        }

        private static readonly int[] WaveSizes = { 2, 3, 5 };
        private float PlayerRange => 1.30f + (reachLevel - 1) * 0.12f;
        private const float PlayerMoveSpeed = 3.4f;
        private const float StickDeadZone = 0.065f;
        private const float StickFullSpeedAt = 0.78f;
        private const float PlayerBladeExtension = 0.40f;
        private const float PlayerBladeHitCenter = 0.24f + PlayerBladeExtension * 0.5f;
        private const float PlayerBladeHitRadius = 0.59f + PlayerBladeExtension * 0.5f;
        private const float EnemyRange = 0.94f;
        private const float EnemyBladeScale = 0.61f;
        private const float EnemyOrbitSpeed = 62f;
        private static readonly Color Ink = new Color32(23, 45, 93, 255);
        private static readonly Color Ice = new Color32(239, 251, 255, 255);
        private static readonly Color32[] ConfettiColors =
        {
            new(255, 210, 68, 255), new(62, 211, 255, 255), new(255, 103, 161, 255),
            new(110, 231, 138, 255), new(164, 125, 255, 255)
        };
        private Camera view;
        private Material floorMaterial;
        private Material laserCoreMaterial;
        private Material laserEdgeMaterial;
        private Material enemyLaserMaterial;
        private Material gripMaterial;
        private Material guardMaterial;
        private Material shadowMaterial;
        private Texture2D shadowTexture;
        private Texture2D resultGlowTexture;
        private Texture2D progressStripes;
        private float displayedProgress;
        private float progressVelocity;
        private int totalOpponents;
        private const float GroundChunk = 12f;
        private const float PitMin = 2.4f;
        private const float PitMax = 6.4f;
        private const float ArenaEdge = GroundChunk;
        private const float ActorEdge = ArenaEdge - 0.48f;
        private static readonly Vector3 CameraOffset = new(0f, 13f, -5.2f);
        private Material lineMaterial;
        private ParticleSystem clashSparks;
        private ParticleSystem killSparks;
#if UNITY_ANDROID && !UNITY_EDITOR
        private float nextHapticAt;
#endif
        private Material trailMaterial;
        private readonly Dictionary<(float radius, bool shortBlade, bool reverse), Mesh> swordTrails = new();
        private float killShakeUntil;
        private AudioSource effectsAudio;
        private AudioClip cutClip;
        private readonly AudioClip[] impactClips = new AudioClip[5];
        private int nextImpactClip;
        private AudioClip pickupClip;
        private AudioClip tapClip;
        private AudioSource coinAudio;
        private AudioClip coinClip;
        private AudioClip purchaseClip;
        private AudioClip insufficientCoinsClip;
        private int soundedCoins;
        private float hitstopUntil;
        private float timeScaleBeforeHitstop;
        private bool hitstopActive;
        private VoxelRobot player;
        private readonly List<Opponent> opponents = new();
        private readonly List<VoxelRobot> burningRobots = new();
        private int waveIndex;
        private int enemiesLeft;
        private float nextWaveAt;
        private Transform orbitBlade;
        private Transform bonusBlade;
        private Transform buffOrb;
        private ParticleSystem buffParticles;
        private Material buffOrbMaterial;
        private Vector3 buffSpawn;
        private float buffUntil;
        private float buffAppearedAt;
        private float nextBuffAt;
        private const float DoubleSwordDuration = 8f;
        private const float BuffOpeningDuration = 0.48f;
        private float orbitAngle;
        private Vector2 move;
        [SerializeField] private GameObject fixedJoystickPrefab;
        private FixedJoystick joystick;
        private RectTransform joystickBase;
        private RectTransform joystickHandle;
        private float unit;
        private State state;
        private int roundCoins;
        private int level = 1;
        private int wallet;
        private float coinFlightAt = -1f;
        private const float CoinFlightDuration = 0.46f;
        private const float CoinFlightStagger = 0.04f;
        private const float ResultTitleExit = 0.26f;
        private const float ResultOverlayExit = 0.24f;
        private float menuOpenedAt;
        private float menuExit;
        private Tween menuExitTween;
        private float CoinFlightEnd => FlyingCoins > 0 ? CoinFlightDuration + (FlyingCoins - 1) * CoinFlightStagger + 0.14f : 0f;
        private float ResultExitAge => coinFlightAt < 0f ? 0f : Mathf.Max(0f, Time.unscaledTime - coinFlightAt - CoinFlightEnd);
        private float MenuReveal => Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - menuOpenedAt) / 0.34f) * (1f - menuExit);
        private int FlyingCoins => Mathf.Min(roundCoins, 12);
        private int reachLevel = 1;
        private int speedLevel = 1;
        private Rect reachCard;
        private Rect speedCard;
        private sealed class UpgradeFeedback
        {
            public float RejectedAt = float.NegativeInfinity;
            public float Scale = 1f;
            public Tween PurchaseTween;
        }

        private readonly UpgradeFeedback reachFeedback = new();
        private readonly UpgradeFeedback speedFeedback = new();
        private float resultAt;
        private const float ResultDelay = 0.45f;
        private const float ResultFade = 0.70f;
        private float ResultAge => Time.unscaledTime - resultAt;
        private const float RewardDelay = 0.23f;
        private const float RewardCountDuration = 0.72f;
        private float ContinueDelay => RewardDelay + (roundCoins > 0 ? RewardCountDuration : 0.16f);
        private bool CanContinue => coinFlightAt < 0f && ResultAge >= ResultDelay + ResultFade + ContinueDelay;

        private void Start()
        {
            foreach (int size in WaveSizes)
                totalOpponents += size;
            cutClip = Resources.Load<AudioClip>("LaserCutDry");
            impactClips[0] = Resources.Load<AudioClip>("LaserImpact");
            for (int i = 1; i < impactClips.Length; i++)
                impactClips[i] = Resources.Load<AudioClip>($"LaserImpact{i + 1}");
            pickupClip = Resources.Load<AudioClip>("DoubleSwordPickup");
            tapClip = Resources.Load<AudioClip>("UiTap");
            coinClip = Resources.Load<AudioClip>("CoinArrival");
            purchaseClip = Resources.Load<AudioClip>("CashRegister");
            insufficientCoinsClip = Resources.Load<AudioClip>("InsufficientCoins");
            coinAudio = gameObject.AddComponent<AudioSource>();
            coinAudio.playOnAwake = false;
            coinAudio.spatialBlend = 0f;
            effectsAudio = gameObject.AddComponent<AudioSource>();
            effectsAudio.playOnAwake = false;
            effectsAudio.spatialBlend = 0f;
            view = Camera.main;
            view.orthographic = true;
            FitCamera();
            view.transform.position = CameraOffset;
            view.transform.LookAt(new Vector3(0f, 0.25f, 0f));
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color32(10, 17, 30, 255);

            Shader lit = Resources.Load<Material>("ArenaLit")?.shader
                ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader groundShader = Resources.Load<Shader>("ArenaGround");
            floorMaterial = new Material(groundShader != null ? groundShader : lit);
            laserCoreMaterial = new Material(lit) { color = new Color32(214, 254, 255, 255) };
            laserCoreMaterial.EnableKeyword("_EMISSION");
            laserCoreMaterial.SetColor("_EmissionColor", new Color(0.65f, 0.96f, 1f) * 2.4f);
            laserEdgeMaterial = new Material(lit) { color = new Color32(24, 178, 246, 255) };
            laserEdgeMaterial.EnableKeyword("_EMISSION");
            laserEdgeMaterial.SetColor("_EmissionColor", new Color(0.02f, 0.43f, 0.95f));
            enemyLaserMaterial = new Material(lit) { color = new Color32(255, 153, 44, 255) };
            enemyLaserMaterial.EnableKeyword("_EMISSION");
            enemyLaserMaterial.SetColor("_EmissionColor", new Color(1f, 0.25f, 0.025f) * 1.5f);
            gripMaterial = new Material(lit) { color = new Color32(43, 51, 72, 255) };
            guardMaterial = new Material(lit) { color = new Color32(252, 181, 73, 255) };
            lineMaterial = new Material(Shader.Find("Sprites/Default"));
            trailMaterial = new Material(Resources.Load<Shader>("LaserTrail") ?? lineMaterial.shader);
            CreateGround();
            CreateContactShadowMaterial();
            resultGlowTexture = CreateRadialTexture(96, new Color32(174, 215, 255, 255));

            orbitBlade = CreateOrbitBlade(false);
            bonusBlade = CreateOrbitBlade(false);
            bonusBlade.gameObject.SetActive(false);
            CreateDoubleSwordPickup(lit);
            CreateClashSparks();
            killSparks = CreateKillSparks();
            CreateJoystick();
            Restart(showMenu: true);
        }

        private void Update()
        {
            if (state == State.Playing || state == State.Victory)
            {
                displayedProgress = Mathf.SmoothDamp(displayedProgress, (float)roundCoins / totalOpponents,
                    ref progressVelocity, 0.14f, Mathf.Infinity, Time.unscaledDeltaTime);
            }
            if (hitstopActive && Time.unscaledTime >= hitstopUntil)
                EndHitstop();

            FitCamera();
            if (coinFlightAt >= 0f && coinClip != null)
            {
                int arrived = CountCoinArrivals(Time.unscaledTime - coinFlightAt);
                if (arrived > soundedCoins)
                {
                    soundedCoins = arrived;
                    coinAudio.pitch = 0.88f + (arrived - 1) * 0.045f;
                    coinAudio.PlayOneShot(coinClip, 0.25f);
                }
            }
            if (coinFlightAt >= 0f && ResultExitAge >= ResultTitleExit + ResultOverlayExit)
            {
                wallet += roundCoins;
                coinFlightAt = -1f;
                Restart(showMenu: true);
                return;
            }

            LayoutControls();
            ReadInput();
            if (state == State.Menu)
                AdvancePlayerBlade();
            if (state != State.Playing)
                return;

            MovePlayer();
            UpdateDoubleSword();
            MoveOrbitBlade();
            if (state != State.Playing)
                return;

            if (nextWaveAt > 0f && Time.time >= nextWaveAt)
                SpawnWave();
            foreach (Opponent opponent in opponents)
            {
                if (!opponent.Defeated)
                    MoveEnemy(opponent);
                if (state != State.Playing)
                    break;
            }
        }

        private void FitCamera() => view.orthographicSize = Mathf.Max(6.25f, 4.8f / view.aspect);

        private void LateUpdate()
        {
            for (int i = burningRobots.Count - 1; i >= 0; i--)
            {
                if (burningRobots[i].HasFragments)
                    continue;

                Destroy(burningRobots[i].gameObject);
                burningRobots.RemoveAt(i);
            }

            Vector3 position = player.transform.position;
            position.y = 0f;
            float shake = Mathf.Clamp01((killShakeUntil - Time.time) / 0.18f);
            float phase = Time.time * 118f;
            Vector3 impactOffset = new Vector3(Mathf.Sin(phase), 0f, Mathf.Cos(phase * 0.83f)) * (0.17f * shake * shake);
            view.transform.position = position + CameraOffset + impactOffset;
        }

        private void CreateGround()
        {
            for (int z = -1; z <= 0; z++)
            for (int x = -1; x <= 0; x++)
            {
                var chunk = new GameObject("Ground chunk").transform;
                chunk.SetParent(transform, false);
                chunk.localPosition = new Vector3(x * GroundChunk, 0f, z * GroundChunk);
                AddGroundSection(chunk, 0f, PitMin, 0f, GroundChunk);
                AddGroundSection(chunk, PitMax, GroundChunk, 0f, GroundChunk);
                AddGroundSection(chunk, PitMin, PitMax, 0f, PitMin);
                AddGroundSection(chunk, PitMin, PitMax, PitMax, GroundChunk);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                MakeBlock("Arena boundary", transform, new Vector3(side * ArenaEdge, 0.2f, 0f),
                    new Vector3(0.32f, 0.63f, ArenaEdge * 2f + 0.32f), gripMaterial, true);
                MakeBlock("Arena boundary", transform, new Vector3(0f, 0.2f, side * ArenaEdge),
                    new Vector3(ArenaEdge * 2f, 0.63f, 0.32f), gripMaterial, true);
            }
        }

        private void AddGroundSection(Transform chunk, float xMin, float xMax, float zMin, float zMax)
        {
            MakeBlock("Ground section", chunk, new Vector3((xMin + xMax) * 0.5f, -1.25f, (zMin + zMax) * 0.5f),
                new Vector3(xMax - xMin, 2.5f, zMax - zMin), floorMaterial, true);
        }

        private static Vector3 ClampToArena(Vector3 point)
        {
            point.x = Mathf.Clamp(point.x, -ActorEdge, ActorEdge);
            point.z = Mathf.Clamp(point.z, -ActorEdge, ActorEdge);
            return point;
        }

        private static bool IsPit(Vector3 point, float edgeClearance = -0.12f)
        {
            float x = Mathf.Repeat(point.x, GroundChunk);
            float z = Mathf.Repeat(point.z, GroundChunk);
            return x > PitMin - edgeClearance && x < PitMax + edgeClearance
                && z > PitMin - edgeClearance && z < PitMax + edgeClearance;
        }

        private Transform CreateOrbitBlade(bool enemy)
        {
            Transform blade = new GameObject(enemy ? "Enemy laser sword" : "Player laser sword").transform;
            blade.SetParent(transform, false);

            float extension = enemy ? 0f : PlayerBladeExtension;
            float bladeCenter = 0.13f + extension * 0.5f;
            MakeBlock("Laser edge", blade, new Vector3(0f, 0f, bladeCenter),
                new Vector3(0.21f, 0.09f, 0.99f + extension), enemy ? enemyLaserMaterial : laserEdgeMaterial);
            MakeBlock("Laser core", blade, new Vector3(0f, 0.045f, bladeCenter),
                new Vector3(0.10f, 0.035f, 0.94f + extension), laserCoreMaterial);
            MakeBlock("Emitter", blade, new Vector3(0f, 0f, -0.37f),
                new Vector3(0.25f, 0.15f, 0.13f), guardMaterial);
            MakeBlock("Grip", blade, new Vector3(0f, 0f, -0.54f),
                new Vector3(0.15f, 0.14f, 0.27f), gripMaterial);

            if (enemy)
                blade.localScale = Vector3.one * EnemyBladeScale;

            blade.gameObject.AddComponent<MeshFilter>();
            var trail = blade.gameObject.AddComponent<MeshRenderer>();
            trail.sharedMaterial = trailMaterial;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            return blade;
        }

        private void CreateContactShadowMaterial()
        {
            shadowTexture = CreateRadialTexture(32, new Color32(18, 30, 52, 52));
            shadowMaterial = new Material(lineMaterial) { mainTexture = shadowTexture };
        }

        private static Texture2D CreateRadialTexture(int size, Color32 color)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2((x + 0.5f) * 2f / size - 1f, (y + 0.5f) * 2f / size - 1f);
                float alpha = Mathf.Clamp01(1f - point.sqrMagnitude);
                pixels[y * size + x] = new Color32(color.r, color.g, color.b, (byte)(color.a * alpha * alpha));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void AddContactShadow(Transform actor)
        {
            var shadow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shadow.name = "Soft contact shadow";
            shadow.GetComponent<Collider>().enabled = false;
            shadow.transform.SetParent(actor, false);
            shadow.transform.localPosition = Vector3.up * 0.013f;
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shadow.transform.localScale = new Vector3(1.5f, 1.16f, 1f);
            var renderer = shadow.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shadowMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void MoveOrbitBlade()
        {
            Vector3 previous = orbitBlade.TransformPoint(0f, 0f, PlayerBladeHitCenter);
            Vector3 bonusPrevious = bonusBlade.TransformPoint(0f, 0f, PlayerBladeHitCenter);
            AdvancePlayerBlade();
            StrikeWithBlade(orbitBlade, previous);
            if (state == State.Playing && bonusBlade.gameObject.activeSelf)
            {
                PlaceOrbitBlade(bonusBlade, player.transform.position, orbitAngle + 180f, PlayerRange);
                StrikeWithBlade(bonusBlade, bonusPrevious);
            }
        }

        private void StrikeWithBlade(Transform blade, Vector3 previous)
        {
            Vector3 bladeStart = blade.TransformPoint(0f, 0f, -0.34f);
            Vector3 bladeEnd = blade.TransformPoint(0f, 0f, 0.625f + PlayerBladeExtension);
            player.SliceFragments(bladeStart, bladeEnd);
            foreach (VoxelRobot robot in burningRobots)
                robot.SliceFragments(bladeStart, bladeEnd);

            Vector3 travel = blade.TransformPoint(0f, 0f, PlayerBladeHitCenter) - previous;
            travel.y = 0f;
            foreach (Opponent opponent in opponents)
            {
                opponent.Robot.SliceFragments(bladeStart, bladeEnd);
                if (opponent.Defeated)
                    continue;

                VoxelRobot enemy = opponent.Robot;
                Vector3 offset = enemy.transform.position - previous;
                offset.y = 0f;
                float fraction = travel.sqrMagnitude > 0.0001f
                    ? Mathf.Clamp01(Vector3.Dot(offset, travel) / travel.sqrMagnitude)
                    : 0f;
                if ((offset - travel * fraction).sqrMagnitude > PlayerBladeHitRadius * PlayerBladeHitRadius ||
                    !enemy.Cut(new Plane(new Vector3(0.26f, 1f, 0.16f), enemy.transform.position + Vector3.up * 1.12f), detachCore: true))
                    continue;

                PlayKillEffect(enemy.transform.position);
                DefeatOpponent(opponent);
                if (enemiesLeft == 0)
                    break;
            }
        }

        private void DefeatOpponent(Opponent opponent)
        {
            opponent.Defeated = true;
            roundCoins++;
            opponent.Blade.gameObject.SetActive(false);
            enemiesLeft--;
            if (enemiesLeft > 0)
                return;

            if (waveIndex == WaveSizes.Length - 1)
                Finish(State.Victory);
            else
                nextWaveAt = Time.time + 1.35f;
        }

        private void CreateClashSparks()
        {
            var sparks = new GameObject("Sword clash sparks");
            sparks.SetActive(false);
            sparks.transform.SetParent(transform, false);
            clashSparks = sparks.AddComponent<ParticleSystem>();
            var main = clashSparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.13f, 0.30f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.10f);
            main.gravityModifier = 0.5f;
            var emission = clashSparks.emission;
            emission.enabled = false;
            var shape = clashSparks.shape;
            shape.enabled = false;
            var size = clashSparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = trailMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1.6f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            sparks.SetActive(true);
        }

        private void ShowBladeClash(Opponent opponent)
        {
            if (Time.time < opponent.NextClashAt)
                return;

            if (!TryBladeIntersection(orbitBlade, opponent.Blade, out Vector3 contact) &&
                (!bonusBlade.gameObject.activeSelf || !TryBladeIntersection(bonusBlade, opponent.Blade, out contact)))
                return;

            opponent.NextClashAt = Time.time + 0.14f;
            for (int i = 0; i < 13; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                var spark = new ParticleSystem.EmitParams
                {
                    position = contact + Vector3.up * 0.08f,
                    velocity = new Vector3(direction.x, Random.Range(0.25f, 0.75f), direction.y) * Random.Range(2f, 5f),
                    startColor = i % 3 == 0 ? new Color32(107, 223, 255, 255) : new Color32(255, 224, 135, 255)
                };
                clashSparks.Emit(spark, 1);
            }
        }

        private static bool TryBladeIntersection(Transform playerSword, Transform enemySword, out Vector3 contact)
        {
            Vector3 start = playerSword.TransformPoint(0f, 0f, -0.34f);
            Vector3 playerSegment = playerSword.TransformPoint(0f, 0f, 0.625f + PlayerBladeExtension) - start;
            Vector3 enemyStart = enemySword.TransformPoint(0f, 0f, -0.34f);
            Vector3 enemySegment = enemySword.TransformPoint(0f, 0f, 0.625f) - enemyStart;
            Vector3 separation = enemyStart - start;
            float cross = Vector3.Cross(playerSegment, enemySegment).y;
            if (Mathf.Abs(cross) < 0.0001f)
            {
                contact = default;
                return false;
            }

            float alongPlayer = Vector3.Cross(separation, enemySegment).y / cross;
            float alongEnemy = Vector3.Cross(separation, playerSegment).y / cross;
            contact = start + playerSegment * alongPlayer;
            return alongPlayer >= 0f && alongPlayer <= 1f && alongEnemy >= 0f && alongEnemy <= 1f;
        }

        private void CreateDoubleSwordPickup(Shader lit)
        {
            var pickup = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pickup.name = "Double sword pickup";
            pickup.GetComponent<Collider>().enabled = false;
            buffOrb = pickup.transform;
            buffOrb.SetParent(transform, false);
            buffOrbMaterial = new Material(lit) { color = new Color32(38, 210, 243, 255) };
            buffOrbMaterial.EnableKeyword("_EMISSION");
            buffOrbMaterial.SetColor("_EmissionColor", new Color(0.01f, 0.42f, 0.68f));
            pickup.GetComponent<MeshRenderer>().sharedMaterial = buffOrbMaterial;
            pickup.SetActive(false);

            var sparks = new GameObject("Double sword sparks");
            sparks.SetActive(false);
            sparks.transform.SetParent(transform, false);
            buffParticles = sparks.AddComponent<ParticleSystem>();
            var main = buffParticles.main;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.54f, 0.86f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.115f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.38f);
            main.gravityModifier = -0.23f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color32(35, 177, 255, 215), new Color32(189, 248, 255, 255));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 100;
            var emission = buffParticles.emission;
            emission.rateOverTime = 84f;
            var shape = buffParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.9f;
            shape.radiusThickness = 0.60f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var size = buffParticles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = trailMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            sparks.SetActive(true);
        }

        private void UpdateDoubleSword()
        {
            if (!buffOrb.gameObject.activeSelf && Time.time >= nextBuffAt)
            {
                for (int attempt = 0; attempt < 18; attempt++)
                {
                    Vector2 direction = Random.insideUnitCircle.normalized;
                    Vector3 candidate = player.transform.position + new Vector3(direction.x, 0f, direction.y) * Random.Range(2f, 3.8f);
                    Vector3 spot = ClampToArena(candidate);
                    if (IsPit(spot, 0.7f) || (spot - player.transform.position).sqrMagnitude < 3.2f)
                        continue;

                    buffSpawn = spot;
                    buffAppearedAt = Time.time;
                    buffOrb.localScale = Vector3.zero;
                    buffOrb.gameObject.SetActive(true);
                    break;
                }
                nextBuffAt = Time.time + (buffOrb.gameObject.activeSelf ? 17f : 0.5f);
            }

            if (buffOrb.gameObject.activeSelf)
            {
                float bob = Mathf.Sin(Time.time * 5f);
                float opening = Mathf.Clamp01((Time.time - buffAppearedAt) / BuffOpeningDuration);
                float pop = Mathf.SmoothStep(0f, 1f, opening) + Mathf.Sin(opening * Mathf.PI) * 0.22f;
                buffOrb.position = buffSpawn + Vector3.up * (0.16f + opening * (0.46f + bob * 0.12f));
                buffOrb.localScale = Vector3.one * ((0.75f + bob * 0.055f) * pop);
                if (opening >= 1f && (player.transform.position - buffSpawn).sqrMagnitude <= 0.83f * 0.83f)
                {
                    buffOrb.gameObject.SetActive(false);
                    buffUntil = Time.time + DoubleSwordDuration;
                    if (pickupClip != null)
                        effectsAudio.PlayOneShot(pickupClip, 0.36f);
                    PlaceOrbitBlade(bonusBlade, player.transform.position, orbitAngle + 180f, PlayerRange);
                    bonusBlade.gameObject.SetActive(true);
                    if (!buffParticles.isPlaying)
                        buffParticles.Play();
                }
            }

            float left = buffUntil - Time.time;
            if (left <= 0f)
            {
                if (bonusBlade.gameObject.activeSelf)
                {
                    bonusBlade.gameObject.SetActive(false);
                    buffParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                return;
            }
            buffParticles.transform.position = player.transform.position + Vector3.up * 0.15f;
        }

        private void ClearDoubleSword()
        {
            buffUntil = 0f;
            bonusBlade.gameObject.SetActive(false);
            buffOrb.gameObject.SetActive(false);
            buffParticles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void PlayKillEffect(Vector3 position)
        {
            if (state == State.Playing)
            {
                killShakeUntil = Time.time + 0.18f;
                if (!hitstopActive && cutClip != null)
                    effectsAudio.PlayOneShot(cutClip, 0.76f);
                if (!hitstopActive)
                    PlayImpactHaptic();
                BeginHitstop();
            }

            var effect = new GameObject("Kill VFX");
            effect.transform.SetParent(transform, true);
            effect.transform.position = position;

            var ring = MakeImpactLine(effect.transform, "Gold shockwave", 32, loop: true);
            var echo = MakeImpactLine(effect.transform, "White shockwave", 32, loop: true);
            var slash = MakeImpactLine(effect.transform, "Cut flash", 2);
            slash.SetPosition(0, new Vector3(-0.88f, 0.85f, -0.37f));
            slash.SetPosition(1, new Vector3(0.88f, 1.29f, 0.37f));

            for (int i = 0; i < 40; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                var spark = new ParticleSystem.EmitParams
                {
                    position = position + Vector3.up * 1.08f,
                    velocity = new Vector3(direction.x, Random.Range(0.35f, 1.2f), direction.y) * Random.Range(2f, 6f)
                };
                killSparks.Emit(spark, 1);
            }

            StartCoroutine(ExpandKillRing(ring, 0f, 0.34f, 1.65f, new Color(1f, 0.53f, 0.11f)));
            StartCoroutine(ExpandKillRing(echo, 0.055f, 0.29f, 1.12f, new Color(1f, 0.93f, 0.69f)));
            StartCoroutine(FadeCutFlash(slash));
            Destroy(effect, 0.8f);
        }

        private ParticleSystem CreateKillSparks()
        {
            var burstObject = new GameObject("Hot burst");
            burstObject.SetActive(false);
            burstObject.transform.SetParent(transform, false);
            var burst = burstObject.AddComponent<ParticleSystem>();
            var main = burst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.034f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color32(255, 137, 29, 255), new Color32(255, 249, 183, 255));
            main.gravityModifier = 0.9f;
            main.maxParticles = 320;
            var emission = burst.emission;
            emission.enabled = false;
            var shape = burst.shape;
            shape.enabled = false;
            burst.GetComponent<ParticleSystemRenderer>().sharedMaterial = lineMaterial;
            burstObject.SetActive(true);
            return burst;
        }

        private void PlayImpactHaptic()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Time.unscaledTime < nextHapticAt)
                return;
            nextHapticAt = Time.unscaledTime + 0.09f;
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            activity?.Call("runOnUiThread", new AndroidJavaRunnable(PerformAndroidHaptic));
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void PerformAndroidHaptic()
        {
            using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
            using AndroidJavaObject window = activity?.Call<AndroidJavaObject>("getWindow");
            using AndroidJavaObject view = window?.Call<AndroidJavaObject>("getDecorView");
            using var feedback = new AndroidJavaClass("android.view.HapticFeedbackConstants");
            view?.Call<bool>("performHapticFeedback", feedback.GetStatic<int>("CLOCK_TICK"));
        }
#endif

        private void BeginHitstop()
        {
            if (hitstopActive || Time.timeScale <= 0f)
                return;

            hitstopActive = true;
            timeScaleBeforeHitstop = Time.timeScale;
            hitstopUntil = Time.unscaledTime + 0.055f;
            Time.timeScale *= 0.08f;
        }

        private void EndHitstop()
        {
            if (!hitstopActive)
                return;

            Time.timeScale = timeScaleBeforeHitstop;
            hitstopActive = false;
        }

        private void OnDisable() => EndHitstop();

        private LineRenderer MakeImpactLine(Transform parent, string label, int points, bool loop = false)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = lineMaterial;
            line.loop = loop;
            line.useWorldSpace = false;
            line.positionCount = points;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        private static IEnumerator FadeCutFlash(LineRenderer slash)
        {
            slash.enabled = true;
            for (float age = 0f; age < 0.19f; age += Time.deltaTime)
            {
                float fade = 1f - age / 0.19f;
                slash.startColor = slash.endColor = new Color(1f, 0.94f, 0.65f, fade);
                slash.startWidth = slash.endWidth = 0.19f * fade;
                yield return null;
            }
            slash.enabled = false;
        }

        private static IEnumerator ExpandKillRing(LineRenderer ring, float delay, float duration, float reach, Color color)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            ring.enabled = true;
            for (float age = 0f; age < duration; age += Time.deltaTime)
            {
                float t = age / duration;
                float remaining = 1f - t;
                float radius = Mathf.Lerp(0.26f, reach, 1f - remaining * remaining);
                for (int i = 0; i < ring.positionCount; i++)
                {
                    float angle = i * (2f * Mathf.PI / ring.positionCount);
                    ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.09f, Mathf.Sin(angle) * radius));
                }
                color.a = remaining * remaining;
                ring.startColor = ring.endColor = color;
                ring.startWidth = ring.endWidth = 0.11f * remaining;
                yield return null;
            }
            ring.enabled = false;
        }

        private IEnumerator DropOpponent(VoxelRobot robot)
        {
            float speed = 0f;
            while (robot != null && robot.transform.position.y > -4f)
            {
                speed += 19f * Time.deltaTime;
                robot.transform.position += Vector3.down * (speed * Time.deltaTime);
                robot.transform.Rotate(Vector3.right, 85f * Time.deltaTime, Space.World);
                yield return null;
            }
            if (robot != null)
                robot.gameObject.SetActive(false);
        }

        private void AdvancePlayerBlade()
        {
            float speed = 195f + (speedLevel - 1) * 23f;
            orbitAngle = Mathf.Repeat(orbitAngle + speed * Time.deltaTime, 360f);
            PlaceOrbitBlade(orbitBlade, player.transform.position, orbitAngle, PlayerRange);
        }

        private void PlaceOrbitBlade(Transform blade, Vector3 center, float angle, float radius, bool reverse = false)
        {
            Vector3 radial = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;
            blade.SetPositionAndRotation(center + radial * radius + Vector3.up * 0.94f,
                Quaternion.LookRotation(radial));

            bool shortBlade = blade.localScale.z < 1f;
            var key = (radius, shortBlade, reverse);
            if (!swordTrails.TryGetValue(key, out Mesh mesh))
            {
                mesh = BuildSwordTrail(radius, shortBlade, reverse);
                swordTrails.Add(key, mesh);
            }

            var filter = blade.GetComponent<MeshFilter>();
            if (filter.sharedMesh != mesh)
                filter.sharedMesh = mesh;
        }

        private static Mesh BuildSwordTrail(float radius, bool shortBlade, bool reverse)
        {
            const int segments = 16;
            float scale = shortBlade ? EnemyBladeScale : 1f;
            float tip = 0.60f + (shortBlade ? 0f : PlayerBladeExtension);
            float sweep = (shortBlade ? 19f : 30f) * Mathf.Deg2Rad * (reverse ? 1f : -1f);
            var vertices = new Vector3[(segments + 1) * 2];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            Color tint = shortBlade ? new Color(1f, 0.59f, 0.18f) : new Color(0.25f, 0.80f, 1f);

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float angle = sweep * t;
                float outer = radius + (tip - 0.035f * t) * scale;
                float inner = outer - (shortBlade ? 0.31f : 0.44f) * scale * (1f - t * 0.98f);
                int vertex = i * 2;
                float sin = Mathf.Sin(angle);
                float cos = Mathf.Cos(angle);
                vertices[vertex] = new Vector3(sin * inner / scale, 0.047f, (cos * inner - radius) / scale);
                vertices[vertex + 1] = new Vector3(sin * outer / scale, 0.047f, (cos * outer - radius) / scale);
                tint.a = 0.46f * (1f - t) * (1f - t);
                colors[vertex] = colors[vertex + 1] = tint;
                uv[vertex] = new Vector2(t, 0f);
                uv[vertex + 1] = new Vector2(t, 1f);
                if (i == segments)
                    continue;

                int triangle = i * 6;
                triangles[triangle] = vertex;
                triangles[triangle + 1] = vertex + 1;
                triangles[triangle + 2] = vertex + 2;
                triangles[triangle + 3] = vertex + 1;
                triangles[triangle + 4] = vertex + 3;
                triangles[triangle + 5] = vertex + 2;
            }

            return new Mesh
            {
                name = "Sword trail ribbon",
                vertices = vertices,
                colors = colors,
                uv = uv,
                triangles = triangles
            };
        }

        private void CreateJoystick()
        {
            if (fixedJoystickPrefab == null)
            {
                Debug.LogError("Robot Arena needs the Fixed Joystick prefab.", this);
                return;
            }

            var controls = new GameObject("Mobile controls", typeof(Canvas), typeof(GraphicRaycaster));
            controls.transform.SetParent(transform, false);
            var canvas = controls.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            if (EventSystem.current == null)
            {
                var events = new GameObject("Input System events", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }

            var instance = Instantiate(fixedJoystickPrefab, controls.transform, false);
            joystick = instance.GetComponent<FixedJoystick>();
            joystick.DeadZone = StickDeadZone;
            joystick.HandleRange = 0.76f;
            joystickBase = (RectTransform)instance.transform;
            joystickHandle = (RectTransform)instance.transform.GetChild(0);
            joystickBase.GetComponent<Image>().color = new Color(0.73f, 0.90f, 1f, 0.65f);
            var handle = joystickHandle.GetComponent<Image>();
            handle.color = new Color(0.94f, 0.98f, 1f, 0.88f);
            handle.raycastTarget = false;
        }

        private void ReadInput()
        {
            move = joystick != null ? ReadStick(joystick.Direction) : Vector2.zero;
            if (state != State.Playing)
            {
                var touch = Touchscreen.current;
                if (touch != null)
                {
                    foreach (var contact in touch.touches)
                    {
                        if (contact.press.wasPressedThisFrame && PressScreen(contact.position.ReadValue()))
                            return;
                    }
                }

                var mouse = Mouse.current;
                if (mouse?.leftButton.wasPressedThisFrame == true && PressScreen(mouse.position.ReadValue()))
                    return;
            }

            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (move.sqrMagnitude == 0f && state == State.Playing)
                move = Vector2.ClampMagnitude(new Vector2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f)), 1f);
            if (state != State.Playing && (state == State.Menu || CanContinue) &&
                keyboard.enterKey.wasPressedThisFrame)
                AdvanceScreen();
        }

        private bool PressScreen(Vector2 position)
        {
            if (state == State.Menu)
            {
                if (menuExitTween != null)
                    return true;

                var point = new Vector2(position.x, Screen.height - position.y);
                if (reachCard.Contains(point))
                {
                    BuyUpgrade(ref reachLevel, reachFeedback);
                    return true;
                }
                if (speedCard.Contains(point))
                {
                    BuyUpgrade(ref speedLevel, speedFeedback);
                    return true;
                }
            }
            else if (!CanContinue)
                return false;

            AdvanceScreen();
            return true;
        }

        private void AdvanceScreen()
        {
            if (state == State.Menu)
            {
                if (menuExitTween != null)
                    return;

                PlayTap();
                menuExitTween = DOTween.To(() => menuExit, value => menuExit = value, 1f, 0.36f)
                    .SetEase(Ease.InOutQuad)
                    .SetUpdate(true)
                    .OnComplete(() => Restart())
                    .OnKill(() => menuExitTween = null);
                return;
            }

            PlayTap();
            if (state == State.Victory)
                level++;

            coinFlightAt = Time.unscaledTime;
            soundedCoins = 0;
        }

        private void PlayTap()
        {
            if (tapClip != null)
                effectsAudio.PlayOneShot(tapClip, 0.23f);
        }

        private static int UpgradePrice(int level) => 6 + (level - 1) * 4;

        private void BuyUpgrade(ref int level, UpgradeFeedback feedback)
        {
            int price = UpgradePrice(level);
            if (wallet < price)
            {
                feedback.RejectedAt = Time.unscaledTime;
                if (insufficientCoinsClip != null)
                    effectsAudio.PlayOneShot(insufficientCoinsClip, 0.30f);
                return;
            }

            wallet -= price;
            level++;
            feedback.PurchaseTween?.Kill();
            feedback.RejectedAt = float.NegativeInfinity;
            feedback.PurchaseTween = DOTween.Sequence()
                .SetUpdate(true)
                .Append(DOTween.To(() => feedback.Scale, value => feedback.Scale = value, 0.94f, 0.07f)
                    .SetEase(Ease.OutQuad))
                .Append(DOTween.To(() => feedback.Scale, value => feedback.Scale = value, 1.075f, 0.12f)
                    .SetEase(Ease.OutCubic))
                .Append(DOTween.To(() => feedback.Scale, value => feedback.Scale = value, 1f, 0.16f)
                    .SetEase(Ease.OutQuad))
                .OnKill(() => feedback.PurchaseTween = null);
            if (purchaseClip != null)
                effectsAudio.PlayOneShot(purchaseClip, 0.48f);
            else
                PlayTap();
        }

        private void MovePlayer()
        {
            Vector3 direction = new Vector3(move.x, 0f, move.y);
            MoveRobot(player, direction * PlayerMoveSpeed, 1500f, avoidPits: true);
        }

        private static Vector2 ReadStick(Vector2 direction)
        {
            float distance = direction.magnitude;
            if (distance <= StickDeadZone)
                return Vector2.zero;

            float input = Mathf.InverseLerp(StickDeadZone, StickFullSpeedAt, distance);
            // Keep a fine range near the center and reach sprint speed before the rim.
            float speed = input * (1.35f - 0.35f * input);
            return direction * (speed / distance);
        }

        private static void MoveRobot(VoxelRobot robot, Vector3 velocity, float turnSpeed = 900f, bool avoidPits = false)
        {
            float delta = Time.deltaTime;
            Vector3 start = robot.transform.position;
            Vector3 end = ClampToArena(start + velocity * delta);
            if (avoidPits && IsPit(end, 0.24f))
            {
                // Keep the free axis so diagonal movement slides along the rim.
                var horizontal = new Vector3(end.x, start.y, start.z);
                var vertical = new Vector3(start.x, start.y, end.z);
                end = !IsPit(horizontal, 0.24f) ? horizontal :
                    !IsPit(vertical, 0.24f) ? vertical : start;
            }
            Vector3 displacement = end - start;
            robot.transform.position = end;
            if (velocity.sqrMagnitude > 0.000001f)
            {
                Quaternion facing = Quaternion.LookRotation(-velocity);
                robot.transform.rotation = Quaternion.RotateTowards(robot.transform.rotation, facing, turnSpeed * delta);
            }
            robot.AnimateWalk(delta > 0f ? displacement.magnitude / delta : 0f, delta);
        }

        private void MoveEnemy(Opponent opponent)
        {
            VoxelRobot enemy = opponent.Robot;
            Vector3 offset = player.transform.position - enemy.transform.position;
            Vector3 oldBladePoint = opponent.Blade.TransformPoint(0f, 0f, 0.24f);
            if (offset.sqrMagnitude > 1.13f * 1.13f)
            {
                Vector3 approach = offset.normalized;
                foreach (Opponent other in opponents)
                {
                    if (other == opponent || other.Defeated)
                        continue;

                    Vector3 away = enemy.transform.position - other.Robot.transform.position;
                    float gap = away.magnitude;
                    if (gap > 0.001f && gap < 0.9f)
                        approach += away / gap * ((0.9f - gap) * 1.6f);
                }
                MoveRobot(enemy, Vector3.ClampMagnitude(approach, 1f) * 1.85f);
            }
            else
            {
                enemy.AnimateWalk(0f, Time.deltaTime);
                if (offset.sqrMagnitude > 0.001f)
                    enemy.transform.rotation = Quaternion.LookRotation(-offset);
            }

            if (IsPit(enemy.transform.position))
            {
                enemy.AnimateWalk(0f, 1f);
                StartCoroutine(DropOpponent(enemy));
                DefeatOpponent(opponent);
                return;
            }

            opponent.BladeAngle = Mathf.Repeat(opponent.BladeAngle + EnemyOrbitSpeed * Time.deltaTime, 360f);
            PlaceOrbitBlade(opponent.Blade, enemy.transform.position, opponent.BladeAngle, EnemyRange);
            ShowBladeClash(opponent);
            Vector3 travel = opponent.Blade.TransformPoint(0f, 0f, 0.24f) - oldBladePoint;
            Vector3 toPlayer = player.transform.position - oldBladePoint;
            toPlayer.y = 0f;
            float fraction = travel.sqrMagnitude > 0.0001f
                ? Mathf.Clamp01(Vector3.Dot(toPlayer, travel) / travel.sqrMagnitude)
                : 0f;
            if ((toPlayer - travel * fraction).sqrMagnitude > 0.41f * 0.41f)
                return;

            Vector3 contact = oldBladePoint + travel * fraction;
            Vector3 towardBody = player.transform.position - contact;
            towardBody.y = 0f;
            Vector3 normal = towardBody.sqrMagnitude > 0.0001f
                ? towardBody.normalized + Vector3.up * 0.65f
                : Vector3.up;
            if (!player.Cut(new Plane(normal, contact), requireGroundSupport: true))
                return;

            PlayImpactHaptic();
            AudioClip impactClip = impactClips[nextImpactClip];
            nextImpactClip = (nextImpactClip + 1) % impactClips.Length;
            if (impactClip != null)
                effectsAudio.PlayOneShot(impactClip, 0.30f);
            if (!player.HasBody)
                Finish(State.Defeat);
        }

        private void Finish(State result)
        {
            state = result;
            ClearDoubleSword();
            resultAt = Time.unscaledTime;
            player.AnimateWalk(0f, 1f);
            foreach (Opponent opponent in opponents)
            {
                if (!opponent.Defeated)
                    opponent.Robot.AnimateWalk(0f, 1f);
                opponent.Blade.gameObject.SetActive(false);
            }
            orbitBlade.gameObject.SetActive(false);
            if (joystick != null)
            {
                joystick.OnPointerUp(null);
                joystick.gameObject.SetActive(false);
            }
        }

        private void Restart(bool showMenu = false)
        {
            ClearDoubleSword();
            if (player != null)
            {
                player.gameObject.SetActive(false);
                Destroy(player.gameObject);
            }
            ClearOpponents();
            foreach (VoxelRobot robot in burningRobots)
                Destroy(robot.gameObject);
            burningRobots.Clear();
            player = MakeRobot("Player", VoxelRobot.Model.Player, new Vector3(0f, 0f, -2.35f), 180f);
            waveIndex = -1;
            roundCoins = 0;
            displayedProgress = 0f;
            progressVelocity = 0f;
            nextBuffAt = Time.time + 4f;
            nextWaveAt = 0f;
            if (!showMenu)
                SpawnWave();
            orbitAngle = 90f;
            PlaceOrbitBlade(orbitBlade, player.transform.position, orbitAngle, PlayerRange);
            orbitBlade.gameObject.SetActive(true);
            if (joystick != null)
                joystick.gameObject.SetActive(!showMenu);
            state = showMenu ? State.Menu : State.Playing;
            if (showMenu)
            {
                menuExit = 0f;
                menuOpenedAt = Time.unscaledTime;
            }
        }

        private void SpawnWave()
        {
            ClearOpponents(keepBurning: true);
            waveIndex++;
            nextWaveAt = 0f;
            enemiesLeft = WaveSizes[waveIndex];

            Vector3 center = player.transform.position;
            float distance = view.orthographicSize / Mathf.Cos(22f * Mathf.Deg2Rad) + 1f;
            float side = waveIndex % 2 == 0 ? 1f : -1f;
            if (Mathf.Abs(center.z + side * distance) > ActorEdge)
                side = -side;
            for (int i = 0; i < enemiesLeft; i++)
            {
                float x = Mathf.Lerp(-0.7f, 0.7f, (i + 1f) / (enemiesLeft + 1f)) * view.orthographicSize * view.aspect;
                float z = side * (distance + (i % 2) * 0.75f);
                Vector3 spawn = ClampToArena(new Vector3(
                    Mathf.Clamp(center.x, -ArenaEdge * 0.55f, ArenaEdge * 0.55f) + x, 0f, center.z + z));
                if (IsPit(spawn, 0.25f))
                    spawn.z = Mathf.Floor(spawn.z / GroundChunk) * GroundChunk + PitMax + 0.5f;
                var robot = MakeRobot("Arena opponent", VoxelRobot.Model.Blade, spawn,
                    side > 0f ? 0f : 180f);
                var blade = CreateOrbitBlade(true);
                float angle = 360f * i / enemiesLeft + 45f;
                PlaceOrbitBlade(blade, robot.transform.position, angle, EnemyRange);
                opponents.Add(new Opponent { Robot = robot, Blade = blade, BladeAngle = angle });
            }
        }

        private void ClearOpponents(bool keepBurning = false)
        {
            foreach (Opponent opponent in opponents)
            {
                if (keepBurning && opponent.Robot.HasFragments)
                    burningRobots.Add(opponent.Robot);
                else
                {
                    opponent.Robot.gameObject.SetActive(false);
                    Destroy(opponent.Robot.gameObject);
                }
                Destroy(opponent.Blade.gameObject);
            }
            opponents.Clear();
        }

        private VoxelRobot MakeRobot(string label, VoxelRobot.Model model, Vector3 position, float angle)
        {
            var actor = new GameObject(label);
            actor.transform.SetParent(transform);
            actor.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, angle, 0f));
            var robot = actor.AddComponent<VoxelRobot>();
            robot.Build(model);
            AddContactShadow(actor.transform);
            return robot;
        }

        private static Transform MakeBlock(string label, Transform parent, Vector3 position, Vector3 scale,
            Material material, bool solid = false)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = label;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = scale;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
            block.GetComponent<Collider>().enabled = solid;
            return block.transform;
        }

        private void LayoutControls()
        {
            Rect safe = Screen.safeArea;
            unit = Mathf.Min(safe.width / 400f, safe.height / 700f);
            float cardWidth = 136f * unit;
            float cardTop = Screen.height - safe.yMin - 110f * unit;
            if (state == State.Menu)
                cardTop += (1f - MenuReveal) * 20f * unit;
            reachCard = new Rect(safe.center.x - cardWidth - 5f * unit, cardTop, cardWidth, 74f * unit);
            speedCard = new Rect(safe.center.x + 5f * unit, cardTop, cardWidth, 74f * unit);
            if (joystickBase != null)
            {
                joystickBase.anchoredPosition = new Vector2(safe.center.x, safe.yMin + 79f * unit);
                joystickBase.sizeDelta = Vector2.one * (124f * unit);
                joystickHandle.sizeDelta = Vector2.one * (56f * unit);
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            LayoutControls();
            Rect safe = Screen.safeArea;
            float top = Screen.height - safe.yMax + 14f * unit;

            if (state == State.Menu)
            {
                DrawMenu(safe, top);
                return;
            }

            if (state == State.Playing)
            {
                var heading = new Rect(safe.xMin, top, safe.width, 22f * unit);
                Label(heading, $"LEVEL {level}", 17f * unit, Color.white);
                float progressTop = heading.yMax + 3f * unit;
                DrawBattleProgress(safe, progressTop);
                DrawDoubleSword(safe, progressTop + 22f * unit);
                return;
            }

            if (state == State.Victory && ResultAge < ResultDelay)
                DrawBattleProgress(safe, top + 25f * unit);
            DrawResult(safe);
        }

        private void DrawDoubleSword(Rect safe, float indicatorTop)
        {
            if (buffOrb.gameObject.activeSelf)
            {
                Vector3 point = view.WorldToScreenPoint(buffOrb.position);
                if (point.z > 0f)
                {
                    float opening = Mathf.Clamp01((Time.time - buffAppearedAt) / BuffOpeningDuration);
                    float size = (24f + 6f * Mathf.Sin(opening * Mathf.PI)) * unit * opening;
                    var symbol = new Rect(point.x - size * 0.5f, Screen.height - point.y - size * 0.5f, size, size);
                    if (size >= 1f)
                    {
                        Panel(symbol, new Color(0.06f, 0.24f, 0.43f, 0.93f * opening), size * 0.5f);
                        DrawDoubleSwordIcon(symbol, opening);
                    }
                }
            }

            float left = buffUntil - Time.time;
            if (left <= 0f)
                return;

            float blink = left >= 2f ? 1f : 0.42f + 0.58f * (0.5f + 0.5f * Mathf.Cos(left * 21f));
            var pill = new Rect(safe.center.x - 103f * unit, indicatorTop, 206f * unit, 36f * unit);
            Panel(pill, new Color(0.03f, 0.14f, 0.28f, blink * 0.94f), 13f * unit);
            DrawDoubleSwordIcon(new Rect(pill.x + 8f * unit, pill.y + 6f * unit, 24f * unit, 24f * unit), blink);
            var title = new Rect(pill.x + 34f * unit, pill.y + 4f * unit, pill.width - 80f * unit, 19f * unit);
            var titleStyle = LabelStyle(12f * unit, new Color(1f, 1f, 1f, blink));
            GUI.Label(title, "DOUBLE SWORD", titleStyle);
            Label(new Rect(pill.xMax - 42f * unit, pill.y + 4f * unit, 34f * unit, 19f * unit),
                $"{Mathf.CeilToInt(left)}s", 13f * unit, new Color(0.45f, 0.9f, 1f, blink));
            var meter = new Rect(pill.x + 40f * unit, pill.yMax - 9f * unit, pill.width - 53f * unit, 3f * unit);
            Panel(meter, new Color(0.17f, 0.39f, 0.57f, blink), unit);
            meter.width *= Mathf.Clamp01(left / DoubleSwordDuration);
            Panel(meter, new Color(0.28f, 0.86f, 1f, blink), Mathf.Min(unit, meter.width * 0.5f));
        }

        private static void DrawDoubleSwordIcon(Rect icon, float alpha)
        {
            Matrix4x4 matrix = GUI.matrix;
            Vector2 center = icon.center;
            GUIUtility.RotateAroundPivot(42f, center);
            DrawSwordGlyph(icon, new Color(0.40f, 0.85f, 1f, alpha));
            GUI.matrix = matrix;
            GUIUtility.RotateAroundPivot(-42f, center);
            DrawSwordGlyph(icon, new Color(0.85f, 0.98f, 1f, alpha));
            GUI.matrix = matrix;
        }

        private static void DrawSwordGlyph(Rect icon, Color blade)
        {
            float w = icon.width;
            float x = icon.center.x;
            Panel(new Rect(x - w * 0.09f, icon.y + w * 0.10f, w * 0.18f, w * 0.53f), blade, w * 0.055f);
            var gold = new Color(1f, 0.77f, 0.29f, blade.a);
            Panel(new Rect(x - w * 0.18f, icon.y + w * 0.60f, w * 0.36f, w * 0.10f), gold, w * 0.04f);
            Panel(new Rect(x - w * 0.055f, icon.y + w * 0.69f, w * 0.11f, w * 0.16f), gold, w * 0.04f);
        }

        private void DrawBattleProgress(Rect safe, float top)
        {
            float trackWidth = safe.width * 0.60f;
            var track = new Rect(safe.center.x - trackWidth * 0.5f, top, trackWidth, 14f * unit);
            Panel(track, new Color32(33, 56, 90, 225), 7f * unit);
            float inset = 2f * unit;
            float width = (track.width - inset * 2f) * Mathf.Clamp01(displayedProgress);
            if (width > 0f)
            {
                var fill = new Rect(track.x + inset, track.y + inset, width, track.height - inset * 2f);
                DrawStripedProgress(fill);
            }

        }

        private void DrawStripedProgress(Rect fill)
        {
            const int height = 20;
            const int width = 18;
            var gold = new Color32(255, 209, 62, 255);
            if (progressStripes == null)
            {
                progressStripes = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    wrapModeU = TextureWrapMode.Repeat,
                    wrapModeV = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var pixels = new Color32[width * height];
                var bright = new Color32(255, 231, 126, 255);
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = (x - y + height * 2) % 18 < 7 ? bright : gold;
                progressStripes.SetPixels32(pixels);
                progressStripes.Apply(false, true);
            }

            float radius = Mathf.Min(fill.width, fill.height) * 0.5f;
            Panel(fill, gold, radius);
            var middle = new Rect(fill.x + radius, fill.y, fill.width - radius * 2f, fill.height);
            if (middle.width > 0f)
            {
                float tileWidth = fill.height * width / height;
                GUI.DrawTextureWithTexCoords(middle, progressStripes,
                    new Rect(radius / tileWidth, 0f, middle.width / tileWidth, 1f));
            }
        }

        private void DrawMenu(Rect safe, float top)
        {
            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * MenuReveal);
            Panel(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0.025f, 0.06f, 0.46f), 0f);
            DrawWallet(WalletRect(safe, top), wallet);
            float opacity = Mathf.Lerp(0.65f, 1f, 0.5f + 0.5f * Mathf.Cos(Time.unscaledTime * 4f));
            var hint = new Rect(safe.xMin, reachCard.y - 62f * unit, safe.width, 40f * unit);
            Label(hint, "Tap to play", 24f * unit, new Color(1f, 1f, 1f, opacity));

            DrawMenuUpgrade(reachCard, "REACH", "\u2194", reachLevel, new Color32(32, 127, 224, 255), reachFeedback);
            DrawMenuUpgrade(speedCard, "SPEED", "\u2191", speedLevel, new Color32(16, 155, 161, 255), speedFeedback);
            GUI.color = previous;
        }

        private Rect WalletRect(Rect safe, float top) =>
            new Rect(safe.xMax - 105f * unit, top, 92f * unit, 38f * unit);

        private void DrawWallet(Rect balance, int amount)
        {
            Panel(balance, Ice, 19f * unit);
            DrawCoin(new Rect(balance.x + 7f * unit, balance.y + 6f * unit, 26f * unit, 26f * unit), 1f);
            Label(new Rect(balance.x + 34f * unit, balance.y, 52f * unit, balance.height),
                amount.ToString(), 20f * unit, Ink);
        }

        private void DrawMenuUpgrade(Rect card, string title, string symbol, int level, Color accent, UpgradeFeedback feedback)
        {
            Matrix4x4 matrix = GUI.matrix;
            if (feedback.Scale != 1f)
                GUIUtility.ScaleAroundPivot(Vector2.one * feedback.Scale, card.center);
            Panel(new Rect(card.x, card.y + 4f * unit, card.width, card.height),
                new Color32(112, 173, 211, 255), 15f * unit);
            Panel(card, Ice, 15f * unit);
            var icon = new Rect(card.x + 10f * unit, card.y + 14f * unit, 41f * unit, 41f * unit);
            Panel(icon, accent, 12f * unit);
            Label(icon, symbol, 27f * unit, Color.white);
            Label(new Rect(card.x + 51f * unit, card.y + 5f * unit, 79f * unit, 34f * unit),
                $"{title} {level}", 14f * unit, Ink);

            int price = UpgradePrice(level);
            var pricePanel = new Rect(card.x + 62f * unit, card.y + 40f * unit, 57f * unit, 23f * unit);
            Color priceColor = wallet >= price ? new Color32(255, 219, 97, 255) : new Color32(202, 232, 247, 255);
            float age = Time.unscaledTime - feedback.RejectedAt;
            float rejection = 1f - Mathf.Clamp01(age / 0.42f);
            if (rejection > 0f)
            {
                pricePanel.x += Mathf.Sin(age * 75f) * rejection * 5.5f * unit;
                priceColor = Color.Lerp(priceColor, new Color32(255, 96, 108, 255), rejection);
            }
            Panel(pricePanel, priceColor, 11f * unit);
            DrawCoin(new Rect(pricePanel.x + 4f * unit, pricePanel.y + 3f * unit, 17f * unit, 17f * unit), 1f);
            Label(new Rect(pricePanel.x + 21f * unit, pricePanel.y, 32f * unit, pricePanel.height),
                price.ToString(), 15f * unit, Ink);
            GUI.matrix = matrix;
        }

        private void DrawResult(Rect safe)
        {
            float age = ResultAge;
            float fade = Mathf.SmoothStep(0f, 1f, (age - ResultDelay) / ResultFade);
            float titleExit = Mathf.SmoothStep(0f, 1f, ResultExitAge / ResultTitleExit);
            float overlayExit = Mathf.SmoothStep(0f, 1f, (ResultExitAge - ResultTitleExit) / ResultOverlayExit);
            fade *= 1f - overlayExit;
            if (fade <= 0f)
                return;

            Panel(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, fade * 0.67f), 0f);
            float revealAge = age - ResultDelay - ResultFade;
            if (revealAge <= 0f)
                return;

            if (state == State.Victory && titleExit < 1f)
                DrawVictoryConfetti(safe, revealAge);

            float center = Screen.height - safe.center.y;
            bool victory = state == State.Victory;
            float titleY = victory ? Screen.height - safe.yMax + safe.height * 0.27f : center - 53f * unit;
            titleY -= titleExit * 23f * unit;
            float titleHeight = (victory ? 74f : 48f) * unit;
            var title = new Rect(safe.xMin, titleY - titleHeight * 0.5f, safe.width, titleHeight);
            if (victory)
            {
                var glow = new Rect(safe.center.x - 141f * unit, titleY - 39f * unit, 282f * unit, 78f * unit);
                Color guiColor = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.16f * (1f - titleExit) * Mathf.SmoothStep(0f, 1f, revealAge / 0.38f));
                GUI.DrawTexture(glow, resultGlowTexture);
                GUI.color = guiColor;
            }
            DrawResultLabel(title, victory ? "VICTORY" : "DEFEAT", (victory ? 53f : 33f) * unit, revealAge, 1f - titleExit);

            float rewardAge = revealAge - RewardDelay;
            float rewardY = center + (victory ? 56f : 11f) * unit;
            if (rewardAge >= 0f && coinFlightAt < 0f)
            {
                var pivot = new Vector2(safe.center.x, rewardY);
                Matrix4x4 matrix = GUI.matrix;
                GUIUtility.ScaleAroundPivot(Vector2.one * ResultPop(rewardAge), pivot);
                float count = Mathf.Clamp01(rewardAge / RewardCountDuration);
                int shownCoins = Mathf.FloorToInt(roundCoins * count);
                DrawCoinReward(pivot.x, pivot.y, Mathf.Clamp01(rewardAge / 0.16f), shownCoins);
                GUI.matrix = matrix;
            }

            Color previousColor = GUI.color;
            GUI.color = new Color(previousColor.r, previousColor.g, previousColor.b, previousColor.a * (1f - overlayExit));
            DrawResultWallet(safe, rewardY);
            GUI.color = previousColor;

            if (CanContinue)
            {
                float hintAge = Mathf.Max(0f, revealAge - ContinueDelay);
                float blink = 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Cos(hintAge * 5f));
                var hint = new Rect(safe.xMin, Screen.height - safe.yMin - 112f * unit, safe.width, 48f * unit);
                DrawResultLabel(hint, "Tap to continue", 24f * unit, hintAge, blink);
            }
        }

        private void DrawResultWallet(Rect safe, float rewardY)
        {
            Rect balance = WalletRect(safe, Screen.height - safe.yMax + 14f * unit);
            if (coinFlightAt < 0f || FlyingCoins == 0)
            {
                DrawWallet(balance, wallet);
                return;
            }

            float age = Time.unscaledTime - coinFlightAt;
            int arrived = CountCoinArrivals(age);
            int credited = roundCoins * arrived / FlyingCoins;
            Matrix4x4 matrix = GUI.matrix;
            if (arrived > 0)
            {
                float sinceArrival = age - CoinFlightDuration - (arrived - 1) * CoinFlightStagger;
                float pulse = 1f + 0.10f * (1f - Mathf.Clamp01(sinceArrival / 0.12f));
                GUIUtility.ScaleAroundPivot(Vector2.one * pulse, balance.center);
            }
            DrawWallet(balance, wallet + credited);
            GUI.matrix = matrix;

            Vector2 start = new Vector2(safe.center.x - 18f * unit, rewardY);
            Vector2 destination = new Vector2(balance.x + 20f * unit, balance.center.y);
            for (int i = Mathf.Max(0, arrived - 4); i < arrived; i++)
                DrawCoinSparks(destination, age - CoinFlightDuration - i * CoinFlightStagger, i);
            for (int i = arrived; i < FlyingCoins; i++)
            {
                float flight = (age - i * CoinFlightStagger) / CoinFlightDuration;
                if (flight < 0f)
                    break;

                float t = Mathf.Clamp01(flight);
                Vector2 position = Vector2.Lerp(start, destination, t * t);
                position.x += Mathf.Sin(t * Mathf.PI) * (i % 2 == 0 ? -1f : 1f) * (26f + i * 5f) * unit;
                float size = Mathf.Lerp(29f, 20f, t) * unit;
                DrawCoin(new Rect(position.x - size * 0.5f, position.y - size * 0.5f, size, size), 1f);
            }
        }

        private int CountCoinArrivals(float age) =>
            Mathf.Clamp(Mathf.FloorToInt((age - CoinFlightDuration) / CoinFlightStagger) + 1, 0, FlyingCoins);

        private void DrawCoinSparks(Vector2 center, float age, int coin)
        {
            float t = Mathf.Clamp01(age / 0.16f);
            if (t >= 1f)
                return;

            for (int i = 0; i < 4; i++)
            {
                float angle = coin * 1.17f + i * Mathf.PI * 0.5f;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 point = center + direction * ((10f + t * 20f) * unit);
                float size = (3.4f - t * 2f) * unit;
                Panel(new Rect(point.x - size * 0.5f, point.y - size * 0.5f, size, size),
                    new Color(1f, 0.77f, 0.23f, 1f - t), size * 0.5f);
            }
        }

        private void DrawVictoryConfetti(Rect safe, float age)
        {
            if (age >= 2.8f)
                return;

            float originY = Screen.height - safe.center.y + 95f * unit;
            Matrix4x4 matrix = GUI.matrix;
            for (int i = 0; i < 72; i++)
            {
                float t = age - i % 17 * 0.038f;
                if (t <= 0f)
                    continue;

                float variation = Mathf.Repeat(i * 0.618034f, 1f);
                bool left = i % 2 == 0;
                float side = left ? 1f : -1f;
                float x = (left ? 0f : Screen.width) + side * (-18f + t * (85f + variation * 105f)) * unit;
                float y = originY + (-t * (195f + variation * 224f) + 188f * t * t) * unit;
                float width = (5f + 5f * variation) * unit;
                float height = (9f + 7f * variation) * unit;
                Color color = ConfettiColors[i % ConfettiColors.Length];
                color.a = Mathf.Clamp01((2.3f - t) * 2f);
                if (color.a <= 0f)
                    continue;

                GUIUtility.RotateAroundPivot(i * 31f + side * t * (130f + variation * 200f), new Vector2(x, y));
                Panel(new Rect(x - width * 0.5f, y - height * 0.5f, width, height), color, unit);
                GUI.matrix = matrix;
            }
        }

        private static float ResultPop(float age)
        {
            float progress = Mathf.Clamp01(age / 0.36f);
            float tail = 1f - progress;
            return 1f + tail * tail * (0.46f * progress - 0.24f * tail) * 2f;
        }

        private static void DrawResultLabel(Rect rect, string text, float size, float age, float opacity = 1f)
        {
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(Vector2.one * ResultPop(age), rect.center);
            Label(rect, text, size, new Color(1f, 1f, 1f, opacity * Mathf.Clamp01(age / 0.16f)));
            GUI.matrix = matrix;
        }

        private void DrawCoinReward(float centerX, float centerY, float alpha, int coins)
        {
            string amount = $"+{coins}";
            var style = LabelStyle(33f * unit, new Color(1f, 0.85f, 0.40f, alpha));
            float textWidth = style.CalcSize(new GUIContent($"+{roundCoins}")).x;
            float size = 38f * unit;
            float gap = 9f * unit;
            float left = centerX - (size + gap + textWidth) * 0.5f;
            var coin = new Rect(left, centerY - size * 0.5f, size, size);
            DrawCoin(coin, alpha);
            GUI.Label(new Rect(coin.xMax + gap, centerY - 27f * unit, textWidth, 54f * unit), amount, style);
        }

        private static void DrawCoin(Rect coin, float alpha)
        {
            Panel(coin, new Color(0.69f, 0.32f, 0.04f, alpha), coin.width * 0.5f);
            DrawCoinRing(coin, 2f, new Color(1f, 0.69f, 0.13f, alpha));
            DrawCoinRing(coin, 5f, new Color(0.86f, 0.46f, 0.045f, alpha));
            DrawCoinRing(coin, 7f, new Color(1f, 0.78f, 0.24f, alpha));
            DrawCoinRing(coin, 13f, new Color(1f, 0.90f, 0.47f, alpha));

            float scale = coin.width / 38f;
            var highlight = new Rect(coin.x + 8f * scale, coin.y + 7f * scale, 7f * scale, 3f * scale);
            Panel(highlight, new Color(1f, 0.96f, 0.71f, alpha), 1.5f * scale);
        }

        private static void DrawCoinRing(Rect coin, float inset, Color color)
        {
            float padding = inset * coin.width / 38f;
            var ring = new Rect(coin.x + padding, coin.y + padding,
                coin.width - padding * 2f, coin.height - padding * 2f);
            Panel(ring, color, ring.width * 0.5f);
        }

        private static void Panel(Rect rect, Color color, float radius) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);

        private static void Label(Rect rect, string text, float size, Color color) =>
            GUI.Label(rect, text, LabelStyle(size, color));

        private static GUISkin labelSkin;
        private static GUIStyle sharedLabelStyle;

        private static GUIStyle LabelStyle(float size, Color color)
        {
            GUISkin skin = GUI.skin;
            if (sharedLabelStyle == null || labelSkin != skin)
            {
                labelSkin = skin;
                sharedLabelStyle = new GUIStyle(skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false
                };
            }
            GUIStyle style = sharedLabelStyle;
            style.fontSize = Mathf.RoundToInt(size);
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            style.focused.textColor = color;
            style.onNormal.textColor = color;
            style.onHover.textColor = color;
            style.onActive.textColor = color;
            style.onFocused.textColor = color;
            return style;
        }

        private void OnDestroy()
        {
            menuExitTween?.Kill();
            reachFeedback.PurchaseTween?.Kill();
            speedFeedback.PurchaseTween?.Kill();
            Destroy(floorMaterial);
            Destroy(laserCoreMaterial);
            Destroy(laserEdgeMaterial);
            Destroy(enemyLaserMaterial);
            Destroy(gripMaterial);
            Destroy(guardMaterial);
            Destroy(shadowMaterial);
            Destroy(shadowTexture);
            Destroy(resultGlowTexture);
            Destroy(progressStripes);
            Destroy(lineMaterial);
            Destroy(trailMaterial);
            Destroy(buffOrbMaterial);
            foreach (Mesh mesh in swordTrails.Values)
                Destroy(mesh);
        }
    }
}
