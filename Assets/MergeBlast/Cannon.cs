using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MergeBlast
{
    public sealed class Cannon : MonoBehaviour
    {
        private CoreArena arena;
        private Camera arenaCamera;
        private Rigidbody2D body;
        private SpriteRenderer leftWheel;
        private SpriteRenderer rightWheel;
        private SpriteRenderer chassis;
        private SpriteRenderer muzzleFlash;
        private Vector3 chassisRestPosition;
        private Vector3 flashScale;
        private Tween shotAnimation;
        private float lastRenderedX;
        private float wheelDegreesPerUnit;
        private float horizontalLimit;
        private float shotInterval;
        private float nextShot;
        private float previousPointerX;
        private float targetX;
        private bool held;
        private bool usingTouch;

        public void Initialize(CoreArena owner, Camera camera, Rigidbody2D rigidBody, float limit, float shotsPerSecond,
            SpriteRenderer leftWheelVisual, SpriteRenderer rightWheelVisual, SpriteRenderer chassisVisual, SpriteRenderer muzzleVisual)
        {
            arena = owner;
            arenaCamera = camera;
            body = rigidBody;
            horizontalLimit = limit;
            shotInterval = 1f / shotsPerSecond;
            targetX = body.position.x;
            leftWheel = leftWheelVisual;
            rightWheel = rightWheelVisual;
            chassis = chassisVisual;
            muzzleFlash = muzzleVisual;
            chassisRestPosition = chassis.transform.localPosition;
            flashScale = muzzleFlash.transform.localScale;
            wheelDegreesPerUnit = Mathf.Rad2Deg / (leftWheel.transform.localScale.x * 0.5f);
            lastRenderedX = transform.position.x;
        }

        private void LateUpdate()
        {
            float currentX = transform.position.x;
            float wheelRotation = -(currentX - lastRenderedX) * wheelDegreesPerUnit;
            leftWheel.transform.Rotate(0f, 0f, wheelRotation);
            rightWheel.transform.Rotate(0f, 0f, wheelRotation);
            lastRenderedX = currentX;
            var tint = arena.PlayerProtectionRemaining > 0f && Mathf.Repeat(arena.PlayerProtectionRemaining * 7f, 1f) < 0.5f
                ? new Color(1f, 0.72f, 0.72f, 0.26f)
                : Color.white;
            chassis.color = leftWheel.color = rightWheel.color = tint;
        }

        private void Update()
        {
            if (arena.DemoRunning)
                return;

            var touch = Touchscreen.current;
            var mouse = Mouse.current;
            bool touchHeld = touch != null && touch.primaryTouch.press.isPressed;
            bool mouseHeld = mouse != null && mouse.leftButton.isPressed;
            if (!touchHeld && !mouseHeld)
            {
                held = false;
                targetX = body.position.x;
                return;
            }

            float pixelX = touchHeld ? touch.primaryTouch.position.ReadValue().x : mouse.position.ReadValue().x;
            if (held && usingTouch == touchHeld)
            {
                float worldUnitsPerPixel = 2f * arenaCamera.orthographicSize * arenaCamera.aspect / arenaCamera.pixelWidth;
                targetX = Mathf.Clamp(targetX + (pixelX - previousPointerX) * worldUnitsPerPixel, -horizontalLimit, horizontalLimit);
            }
            held = true;
            usingTouch = touchHeld;
            previousPointerX = pixelX;
        }

        private void FixedUpdate()
        {
            if (arena.DemoRunning)
                targetX = Mathf.Sin(Time.fixedTime * 1.35f) * horizontalLimit * 0.85f;
            else if (!held || !arena.Running)
                return;

            body.MovePosition(new Vector2(targetX, body.position.y));
            if (Time.fixedTime < nextShot)
                return;

            arena.Fire(new Vector2(targetX, body.position.y + 0.4f));
            AnimateShot();
            nextShot = Mathf.Max(nextShot + shotInterval, Time.fixedTime);
            if (nextShot <= Time.fixedTime)
                nextShot = Time.fixedTime + shotInterval;
        }

        private void AnimateShot()
        {
            shotAnimation?.Kill();
            chassis.transform.localPosition = chassisRestPosition + Vector3.down * 0.088f;
            muzzleFlash.enabled = true;
            muzzleFlash.transform.localScale = flashScale;
            shotAnimation = DOTween.Sequence()
                .Append(chassis.transform.DOLocalMove(chassisRestPosition, 0.13f).SetEase(Ease.OutBack))
                .Insert(0f, muzzleFlash.transform.DOScale(Vector3.zero, 0.085f).SetEase(Ease.InQuad))
                .OnKill(() =>
                {
                    muzzleFlash.enabled = false;
                    shotAnimation = null;
                });
        }

        private void OnDisable()
        {
            shotAnimation?.Kill();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.TryGetComponent<CoreBall>(out var ball) && ball.Alive)
                arena.HitPlayer(ball);
        }
    }
}
