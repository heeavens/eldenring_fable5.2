using System.Collections;
using UnityEngine;

namespace Ashfall
{
    /// <summary>A barrier that slides (portcullis) or swings (door leaves) between two poses.</summary>
    public class Gate : MonoBehaviour
    {
        public Transform[] leaves;
        public Vector3 openOffset = new Vector3(0f, 5f, 0f);
        public Vector3 openEuler = Vector3.zero;
        public bool mirrorSecondLeaf = true;
        public float seconds = 2.2f;
        public bool open;
        public Collider blocker;
        Vector3[] closedPos;
        Quaternion[] closedRot;
        Coroutine routine;

        void Awake()
        {
            closedPos = new Vector3[leaves.Length];
            closedRot = new Quaternion[leaves.Length];
            for (int i = 0; i < leaves.Length; i++)
            {
                closedPos[i] = leaves[i].localPosition;
                closedRot[i] = leaves[i].localRotation;
            }
            Apply(open ? 1f : 0f);
        }

        public void SetOpen(bool value, bool instant = false)
        {
            if (open == value && routine == null) return;
            open = value;
            if (routine != null) StopCoroutine(routine);
            if (instant) { Apply(open ? 1f : 0f); routine = null; return; }
            Sfx.Play("gate", transform.position);
            routine = StartCoroutine(Animate(open ? 1f : 0f));
        }

        IEnumerator Animate(float target)
        {
            float start = target > 0.5f ? 0f : 1f;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / seconds;
                Apply(Mathf.SmoothStep(start, target, t));
                yield return null;
            }
            Apply(target);
            routine = null;
        }

        void Apply(float f)
        {
            for (int i = 0; i < leaves.Length; i++)
            {
                float sign = mirrorSecondLeaf && i % 2 == 1 ? -1f : 1f;
                leaves[i].localPosition = closedPos[i] + openOffset * f;
                leaves[i].localRotation = closedRot[i] * Quaternion.Euler(openEuler * (f * sign));
            }
            if (blocker != null) blocker.enabled = f < 0.6f;
        }
    }
}
