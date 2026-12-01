using UnityEngine;
using UnityEngine.AI;

namespace Ashfall
{
    /// <summary>Registers the baked navigation mesh asset while the scene is loaded.</summary>
    public class NavMeshLoader : MonoBehaviour
    {
        public NavMeshData data;
        NavMeshDataInstance instance;

        void OnEnable()
        {
            if (data != null) instance = NavMesh.AddNavMeshData(data);
        }

        void OnDisable()
        {
            if (instance.valid) instance.Remove();
        }
    }
}
