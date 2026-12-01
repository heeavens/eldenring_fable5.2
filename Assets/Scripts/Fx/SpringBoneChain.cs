using UnityEngine;

namespace Ashfall
{
    /// <summary>
    /// Verlet chain for capes, tabards, manes and tails. Simulates bone tips in world space after
    /// animation and rotates each bone towards its simulated tip, with simple sphere colliders.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class SpringBoneChain : MonoBehaviour
    {
        public Transform[] roots;
        [Range(0f, 1f)] public float damping = 0.12f;
        [Range(0f, 1f)] public float stiffness = 0.06f;
        public float gravity = 9f;
        public Vector3 wind = new Vector3(0.6f, 0f, 0.3f);
        public float windGust = 1.2f;
        public Transform[] colliders;
        public float[] colliderRadii;

        class Node
        {
            public Transform bone, child;
            public Vector3 tip, prevTip, restDir;
            public float length;
            public Quaternion restLocal;
        }

        Node[] nodes;
        Vector3 lastRootPos;

        void Start() { Build(); }

        void Build()
        {
            var list = new System.Collections.Generic.List<Node>();
            foreach (var r in roots)
            {
                var t = r;
                while (t != null && t.childCount > 0)
                {
                    var c = t.GetChild(0);
                    list.Add(MakeNode(t, c, c.localPosition));
                    t = c;
                }
                if (t != null)
                {
                    // Leaf bone: extend along the direction it inherited from its parent.
                    Vector3 local = t.parent != null && t.localPosition.sqrMagnitude > 1e-6f ? Vector3.up * t.localPosition.magnitude : Vector3.up * 0.2f;
                    list.Add(MakeNode(t, null, local));
                }
            }
            nodes = list.ToArray();
            lastRootPos = transform.position;
        }

        Node MakeNode(Transform bone, Transform child, Vector3 localTip)
        {
            var n = new Node { bone = bone, child = child, restLocal = bone.localRotation, restDir = localTip.normalized, length = localTip.magnitude * bone.lossyScale.y };
            n.tip = n.prevTip = bone.TransformPoint(localTip);
            return n;
        }

        public void ResetChain()
        {
            if (nodes == null) return;
            foreach (var n in nodes)
            {
                n.bone.localRotation = n.restLocal;
                n.tip = n.prevTip = n.bone.position + n.bone.rotation * n.restDir * n.length;
            }
        }

        void LateUpdate()
        {
            if (nodes == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            if (dt <= 0f) return;
            // Teleports would whip the chain; snap it instead.
            if ((transform.position - lastRootPos).sqrMagnitude > 16f) ResetChain();
            lastRootPos = transform.position;
            float gust = (Mathf.PerlinNoise(Time.time * 0.7f, 3.1f) - 0.3f) * windGust;
            Vector3 force = Vector3.down * gravity + wind * (1f + gust);
            foreach (var n in nodes)
            {
                n.bone.localRotation = n.restLocal;
                Vector3 head = n.bone.position;
                Vector3 animated = head + n.bone.rotation * n.restDir * n.length;
                Vector3 velocity = (n.tip - n.prevTip) * (1f - damping);
                n.prevTip = n.tip;
                n.tip += velocity + force * (dt * dt);
                n.tip = Vector3.Lerp(n.tip, animated, stiffness);
                if (colliders != null)
                {
                    for (int i = 0; i < colliders.Length; i++)
                    {
                        if (colliders[i] == null) continue;
                        float r = (i < colliderRadii.Length ? colliderRadii[i] : 0.15f) * colliders[i].lossyScale.y;
                        Vector3 d = n.tip - colliders[i].position;
                        if (d.sqrMagnitude < r * r && d.sqrMagnitude > 1e-8f) n.tip = colliders[i].position + d.normalized * r;
                    }
                }
                Vector3 dir = (n.tip - head).normalized;
                n.tip = head + dir * n.length;
                Vector3 current = n.bone.rotation * n.restDir;
                n.bone.rotation = Quaternion.FromToRotation(current, dir) * n.bone.rotation;
            }
        }
    }
}
