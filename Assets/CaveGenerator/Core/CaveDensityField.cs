using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveSystem
{
    /// <summary>
    /// Deterministisches 3D-Value-Noise. Hängt nur von Position und Seed ab, nicht von der Abtastrichtung.
    /// </summary>
    public static class CaveNoise
    {
        public static float Value(Vector3 p, int seed)
        {
            int x0 = Mathf.FloorToInt(p.x);
            int y0 = Mathf.FloorToInt(p.y);
            int z0 = Mathf.FloorToInt(p.z);
            float tx = Smooth(p.x - x0);
            float ty = Smooth(p.y - y0);
            float tz = Smooth(p.z - z0);

            float x00 = Mathf.Lerp(Hash(x0, y0, z0, seed), Hash(x0 + 1, y0, z0, seed), tx);
            float x10 = Mathf.Lerp(Hash(x0, y0 + 1, z0, seed), Hash(x0 + 1, y0 + 1, z0, seed), tx);
            float x01 = Mathf.Lerp(Hash(x0, y0, z0 + 1, seed), Hash(x0 + 1, y0, z0 + 1, seed), tx);
            float x11 = Mathf.Lerp(Hash(x0, y0 + 1, z0 + 1, seed), Hash(x0 + 1, y0 + 1, z0 + 1, seed), tx);
            float y0v = Mathf.Lerp(x00, x10, ty);
            float y1v = Mathf.Lerp(x01, x11, ty);
            return Mathf.Lerp(y0v, y1v, tz);
        }

        public static float Signed(Vector3 p, int seed)
        {
            return Value(p, seed) * 2f - 1f;
        }

        static float Smooth(float t)
        {
            return t * t * (3f - 2f * t);
        }

        static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263 + z * 1274126177 + seed * 140294673;
                n = (n ^ (n >> 13)) * 1274126177;
                n ^= n >> 16;
                return (n & 0x7fffffff) / 2147483647f;
            }
        }
    }

    /// <summary>
    /// Signed-Distance zur Knoten-Polylinie, verformt durch Bodenabflachung und mehrstufiges 3D-Noise.
    /// Negativ = Höhlenluft, positiv = Fels, 0 = Oberfläche.
    /// </summary>
    public sealed class CaveDensityField
    {
        struct Segment
        {
            public Vector3 a;
            public Vector3 b;
            public Vector3 ab;
            public float abLenSq;
            public float radiusA;
            public float radiusB;
            public float reachSq;
            public Bounds bounds;
        }

        readonly CaveProfile _profile;
        readonly Segment[] _segments;
        readonly int _seed;
        readonly float _noiseLimit;
        List<int> _filter;

        public CaveDensityField(CaveProfile profile, IReadOnlyList<CaveNode> nodes, IReadOnlyList<CaveSegment> segments)
        {
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _seed = profile.seed;
            _noiseLimit = Mathf.Max(0.05f, profile.tunnelRadiusMin * 0.42f);

            int count = segments != null ? segments.Count : 0;
            var built = new List<Segment>(count);
            float margin = profile.NoiseMargin;
            for (int i = 0; i < count; i++)
            {
                CaveSegment link = segments[i];
                if (nodes == null || link.from < 0 || link.to < 0 || link.from >= nodes.Count || link.to >= nodes.Count)
                    continue;

                CaveNode na = nodes[link.from];
                CaveNode nb = nodes[link.to];
                Vector3 ab = nb.position - na.position;
                float reach = ab.magnitude * 0.5f + Mathf.Max(na.radius, nb.radius) + margin;
                var bounds = new Bounds(na.position, Vector3.zero);
                bounds.Encapsulate(nb.position);
                bounds.Expand(Mathf.Max(na.radius, nb.radius) + margin);

                built.Add(new Segment
                {
                    a = na.position,
                    b = nb.position,
                    ab = ab,
                    abLenSq = ab.sqrMagnitude,
                    radiusA = na.radius,
                    radiusB = nb.radius,
                    reachSq = reach * reach,
                    bounds = bounds
                });
            }

            _segments = built.ToArray();
        }

        public int SegmentCount => _segments.Length;

        /// <summary>
        /// Beschränkt die nächste Abfrage auf Segmente, die den Chunk berühren.
        /// </summary>
        public void SetSegmentFilter(List<int> filter)
        {
            _filter = filter;
        }

        public void CollectSegments(Bounds area, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < _segments.Length; i++)
            {
                if (_segments[i].bounds.Intersects(area))
                    into.Add(i);
            }
        }

        public float Sample(Vector3 p)
        {
            int count = _filter != null ? _filter.Count : _segments.Length;
            if (count == 0)
                return 8f;

            float best = float.MaxValue;
            float bestRadius = _profile.tunnelRadiusMin;
            float bestY = 0f;

            for (int i = 0; i < count; i++)
            {
                Segment seg = _segments[_filter != null ? _filter[i] : i];
                Vector3 mid = (seg.a + seg.b) * 0.5f;
                if ((p - mid).sqrMagnitude > seg.reachSq)
                    continue;

                float t = seg.abLenSq > 0.000001f ? Mathf.Clamp01(Vector3.Dot(p - seg.a, seg.ab) / seg.abLenSq) : 0f;
                Vector3 closest = seg.a + seg.ab * t;
                float radius = Mathf.Lerp(seg.radiusA, seg.radiusB, t);
                Vector3 offset = p - closest;
                float horizontal = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
                float y = offset.y;
                float depth = Mathf.Clamp01((-y) / Mathf.Max(radius, 0.001f));
                float scale = Mathf.Lerp(1f, _profile.floorFlatten, depth * depth);
                float warped = Mathf.Sqrt(horizontal * horizontal + (y * scale) * (y * scale)) - radius;
                if (warped < best)
                {
                    best = warped;
                    bestRadius = radius;
                    bestY = y;
                }
            }

            if (best == float.MaxValue)
                return 8f;

            float floorBand = Mathf.Clamp01((-bestY) / Mathf.Max(bestRadius, 0.001f));
            float macro = CaveNoise.Signed(p * _profile.macroFrequency, _seed + 11) * _profile.macroAmplitude;
            float meso = CaveNoise.Signed(p * _profile.mesoFrequency, _seed + 101) * _profile.mesoAmplitude;
            meso += CaveNoise.Signed(p * (_profile.mesoFrequency * 2.07f), _seed + 131) * _profile.mesoAmplitude * 0.45f;
            float micro = CaveNoise.Signed(p * _profile.microFrequency, _seed + 503) * _profile.microAmplitude;
            float floor = CaveNoise.Signed(p * (_profile.microFrequency * 0.55f) + new Vector3(19.2f, 3.7f, 8.1f), _seed + 17);
            floor *= _profile.floorRoughness * floorBand;

            float noise = Mathf.Clamp(macro + meso + micro + floor, -_noiseLimit, _noiseLimit);
            return best + noise;
        }

        public Vector3 Gradient(Vector3 p, float epsilon)
        {
            float e = Mathf.Max(0.02f, epsilon);
            float dx = Sample(p + new Vector3(e, 0f, 0f)) - Sample(p - new Vector3(e, 0f, 0f));
            float dy = Sample(p + new Vector3(0f, e, 0f)) - Sample(p - new Vector3(0f, e, 0f));
            float dz = Sample(p + new Vector3(0f, 0f, e)) - Sample(p - new Vector3(0f, 0f, e));
            return new Vector3(dx, dy, dz) / (2f * e);
        }
    }
}
