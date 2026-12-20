#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Keeps the last Distance weights (Mask tab, Mesh part) so "Create" right after "Measure distance" does not measure again (TE-R6).
    // The key is the mesh, the distance, the falloff and the posed vertices of both renderers (a moved bone or a changed
    // other mesh changes them, so a stale result is never reused). Logic of the measure itself: MaskWeightSource.DistanceWeights.
    internal sealed class MaskDistanceCache
    {
        private float[] _weights;
        private Vector3[] _own, _other;
        private int[] _otherTris;
        private UnityEngine.Object _mesh;
        private float _distance;
        private bool _smooth;

        // Number of real measures done (the tests read it).
        internal int Measures { get; private set; }

        // The cached weights when the key matches, else null. The array is shared: callers must not change it.
        internal float[] TryGet(UnityEngine.Object mesh, Vector3[] own, Vector3[] other, int[] otherTris, float distance, bool smooth)
        {
            if (_weights == null || !ReferenceEquals(_mesh, mesh) || !Mathf.Approximately(_distance, distance) || _smooth != smooth) return null;
            if (!Same(_own, own) || !Same(_other, other) || !Same(_otherTris, otherTris)) return null;
            return _weights;
        }

        // Stores a finished measure under its key (copies the arrays: the caller's are rebuilt on every call).
        internal void Put(UnityEngine.Object mesh, Vector3[] own, Vector3[] other, int[] otherTris, float distance, bool smooth, float[] weights)
        {
            _mesh = mesh; _distance = distance; _smooth = smooth; _weights = weights;
            _own = (Vector3[])own.Clone(); _other = (Vector3[])other.Clone(); _otherTris = (int[])otherTris.Clone();
            Measures++;
        }

        internal void Clear() { _weights = null; _own = null; _other = null; _otherTris = null; _mesh = null; }

        private static bool Same(Vector3[] a, Vector3[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static bool Same(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
#endif
