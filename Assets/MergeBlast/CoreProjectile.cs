using UnityEngine;

namespace MergeBlast
{
    public sealed class CoreProjectile : MonoBehaviour
    {
        private readonly RaycastHit2D[] hits = new RaycastHit2D[12];
        private CoreArena arena;
        private Rigidbody2D body;
        private CircleCollider2D hitbox;
        private int damage;
        private float speed;
        private bool active;

        public void Initialize(CoreArena owner, Rigidbody2D rigidBody)
        {
            arena = owner;
            body = rigidBody;
            hitbox = GetComponent<CircleCollider2D>();
        }

        public void Launch(Vector2 position, float launchSpeed, int launchDamage)
        {
            transform.position = position;
            body.position = position;
            speed = launchSpeed;
            damage = launchDamage;
            active = true;
            gameObject.SetActive(true);
        }

        private void FixedUpdate()
        {
            if (!active || !arena.CombatActive)
                return;

            float distance = speed * Time.fixedDeltaTime;
            var filter = new ContactFilter2D { useTriggers = false };
            int count = hitbox.Cast(Vector2.up, filter, hits, distance);
            CoreBall nearest = null;
            float nearestDistance = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                var hit = hits[index];
                if (hit.distance < nearestDistance && hit.collider.TryGetComponent<CoreBall>(out var ball) && ball.Alive)
                {
                    nearest = ball;
                    nearestDistance = hit.distance;
                }
            }

            if (nearest != null)
            {
                Impact(nearest);
                return;
            }

            Vector2 destination = body.position + Vector2.up * distance;
            if (destination.y >= arena.ProjectileLimit)
                Return();
            else
                body.MovePosition(destination);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (active && arena.CombatActive && other.TryGetComponent<CoreBall>(out var ball) && ball.Alive)
                Impact(ball);
        }

        private void Impact(CoreBall ball)
        {
            Return();
            ball.Hit(damage);
        }

        public void Return()
        {
            if (!active)
                return;

            active = false;
            gameObject.SetActive(false);
            arena.Recycle(this);
        }
    }
}
