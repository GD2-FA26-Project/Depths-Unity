using UnityEngine;

namespace Depths.Enemies
{
    public class ShotgunWarning : MonoBehaviour
    {
        [SerializeField]
        private Color warningColor =
            new Color(0.6f, 0f, 1f, 0.35f);

        private SpriteRenderer spriteRenderer;
        private float duration;
        private float timer;

        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        public void Initialize(float fadeDuration)
        {
            duration = fadeDuration;
            timer = 0f;

            if (spriteRenderer != null)
            {
                spriteRenderer.color = warningColor;
            }
        }

        private void Update()
        {
            timer += Time.deltaTime;

            if (spriteRenderer != null)
            {
                Color color = warningColor;
                color.a = warningColor.a *
                    (1f - Mathf.Clamp01(timer / duration));

                spriteRenderer.color = color;
            }

            if (timer >= duration)
            {
                Destroy(gameObject);
            }
        }
    }
}