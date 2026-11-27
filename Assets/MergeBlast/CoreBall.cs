using DG.Tweening;
using TMPro;
using UnityEngine;

namespace MergeBlast
{
    public sealed class CoreBall : MonoBehaviour
    {
        private CoreArena arena;
        private Rigidbody2D body;
        private Collider2D floor;
        private Collider2D leftWall;
        private Collider2D rightWall;
        private SpriteRenderer disc;
        private SpriteRenderer cracks;
        private TextMeshPro healthNumber;
        private Color normalColor;
        private Vector3 normalScale;
        private float bounceSpeed;
        private float degreesPerUnit;
        private float spinDirection = 1f;
        private Tween shellPulse;
        private int health;

        public int MaxHealth { get; private set; }
        public int Health => health;
        public SpriteRenderer Shell => disc;
        public Vector2 Position => body.position;
        public Vector2 Velocity => body.linearVelocity;

        public bool Alive => health > 0;

        public void Initialize(CoreArena owner, Rigidbody2D rigidBody, Collider2D arenaFloor, Collider2D left, Collider2D right,
            SpriteRenderer visual, SpriteRenderer crackVisual, TextMeshPro healthVisual, float bounceHeight, int value)
        {
            MaxHealth = health = value;
            arena = owner;
            body = rigidBody;
            floor = arenaFloor;
            leftWall = left;
            rightWall = right;
            disc = visual;
            cracks = crackVisual;
            normalColor = visual.color;
            normalScale = visual.transform.localScale;
            degreesPerUnit = Mathf.Rad2Deg / (normalScale.x * 0.5f);
            healthNumber = healthVisual;
            bounceSpeed = Mathf.Sqrt(2f * Mathf.Abs(Physics2D.gravity.y * body.gravityScale) * bounceHeight);
        }

        private void LateUpdate()
        {
            float horizontalSpeed = body.linearVelocity.x;
            if (Mathf.Abs(horizontalSpeed) > 0.15f)
                spinDirection = -Mathf.Sign(horizontalSpeed);
            float spin = spinDirection * Mathf.Max(95f, Mathf.Abs(horizontalSpeed) * degreesPerUnit);
            disc.transform.Rotate(0f, 0f, spin * Time.deltaTime);
        }

        public void Hit(int damage)
        {
            if (!Alive)
                return;

            health = Mathf.Max(0, health - damage);
            if (!Alive)
            {
                ShowShatter();
                Remove(true);
                return;
            }

            arena.ShowImpact(transform.position, false);
            healthNumber.SetText("{0}", health);
            float damageFraction = 1f - (float)health / MaxHealth;
            cracks.color = new Color(0.14f, 0.06f, 0.17f, Mathf.Lerp(0.35f, 0.98f, damageFraction));
            shellPulse?.Kill();
            disc.transform.localScale = normalScale;
            disc.color = Color.Lerp(normalColor, Color.white, 0.65f);
            shellPulse = DOTween.Sequence()
                .Append(disc.transform.DOScale(normalScale * 1.16f, 0.045f).SetEase(Ease.OutQuad))
                .Join(DOTween.To(() => disc.color, color => disc.color = color, normalColor, 0.14f))
                .Insert(0.045f, disc.transform.DOScale(normalScale, 0.12f).SetEase(Ease.OutQuad))
                .OnKill(() => shellPulse = null);
        }

        public void AnimateMerge()
        {
            shellPulse?.Kill();
            disc.transform.localScale = Vector3.Scale(normalScale, new Vector3(0.72f, 0.90f, 1f));
            disc.color = Color.Lerp(normalColor, Color.white, 0.65f);
            shellPulse = DOTween.Sequence()
                .Append(disc.transform.DOScale(normalScale * 1.18f, 0.10f).SetEase(Ease.OutQuad))
                .Append(disc.transform.DOScale(normalScale, 0.14f).SetEase(Ease.OutBack))
                .Insert(0.03f, DOTween.To(() => disc.color, color => disc.color = color, normalColor, 0.17f))
                .OnKill(() => shellPulse = null);
        }

        public void Consume() => Remove(false);

        public void ShatterAgainstPlayer()
        {
            ShowShatter();
            Remove(false);
        }

        private void ShowShatter() =>
            arena.ShowShatter(body.position, normalColor, normalScale.x, disc.transform.localEulerAngles.z);

        private void Remove(bool rewarded)
        {
            health = 0;
            arena.BallRemoved(this, rewarded);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDisable()
        {
            shellPulse?.Kill();
            if (disc != null)
            {
                disc.color = normalColor;
                disc.transform.localScale = normalScale;
            }
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            var velocity = body.linearVelocity;
            var other = collision.collider;
            if (other.TryGetComponent<CoreBall>(out var otherBall))
                arena.QueueMerge(this, otherBall);
            if (other == floor)
            {
                velocity.y = bounceSpeed;
                float angleFromVertical = Random.Range(12f, 46f) * Mathf.Deg2Rad;
                velocity.x = bounceSpeed * Mathf.Tan(angleFromVertical) * (Random.value < 0.5f ? -1f : 1f);
            }
            else if (other == leftWall)
                velocity.x = Mathf.Max(0.85f, Mathf.Abs(collision.relativeVelocity.x));
            else if (other == rightWall)
                velocity.x = -Mathf.Max(0.85f, Mathf.Abs(collision.relativeVelocity.x));
            else
                return;

            body.linearVelocity = velocity;
        }
    }
}
