using UnityEngine;

namespace SpaceStationVR.Stage5
{
    internal sealed class Stage5Strut : MonoBehaviour
    {
        public Transform from;
        public Transform to;
        public float radius = .012f;
        public Material material;

        Transform rod;

        void Start()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "S5_StrutRod";
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            go.transform.SetParent(transform, false);
            go.GetComponent<Renderer>().sharedMaterial = material != null ? material : Stage5Surface.Titanium;
            rod = go.transform;
        }

        void LateUpdate()
        {
            if (!from || !to || !rod) return;
            Vector3 a = from.position;
            Vector3 b = to.position;
            Vector3 d = b - a;
            if (d.sqrMagnitude < .0001f) return;
            rod.position = (a + b) * .5f;
            rod.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            rod.localScale = new Vector3(radius * 2f, d.magnitude * .5f, radius * 2f);
        }
    }

}
