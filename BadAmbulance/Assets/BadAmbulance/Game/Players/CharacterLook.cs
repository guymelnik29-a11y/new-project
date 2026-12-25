using UnityEngine;

namespace BadAmbulance
{
    /// <summary>Shows the right medic of the four and its walking, sitting and standing. Works with any four models.</summary>
    public class CharacterLook : MonoBehaviour
    {
        [Tooltip("BIBI, ZIGGY, PEACH, NOODLE")]
        [SerializeField] GameObject[] models = new GameObject[4];

        static readonly int Speed = Animator.StringToHash("Speed"), Sitting = Animator.StringToHash("Sitting");
        Animator animator;
        Vector3 last;
        float speed;

        public void Show(int character)
        {
            for (int i = 0; i < models.Length; i++) if (models[i] != null) models[i].SetActive(i == character);
            animator = character < models.Length && models[character] != null ? models[character].GetComponent<Animator>() : null;
            if (animator != null && animator.runtimeAnimatorController == null) animator = null;
            last = transform.position;
        }

        public void Sit(bool sitting) { if (animator != null) animator.SetBool(Sitting, sitting); }

        void Update()
        {
            if (animator == null || Time.deltaTime <= 0) return;
            Vector3 moved = transform.position - last;
            moved.y = 0;
            last = transform.position;
            speed = Mathf.Lerp(speed, moved.magnitude / Time.deltaTime, 1 - Mathf.Exp(-12 * Time.deltaTime));
            animator.SetFloat(Speed, speed);
        }
    }
}
