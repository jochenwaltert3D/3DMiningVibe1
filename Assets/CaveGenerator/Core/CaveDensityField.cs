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

        /// <summary>
        /// Wert-Noise mit harten Schultern. Liefert geschichtete, kantige Felsbänke statt einer weichen Kissenform.
        /// </summary>
        public static float Faceted(Vector3 p, int seed)
        {
            int x0 = Mathf.FloorToInt(p.x);
            int y0 = Mathf.FloorToInt(p.y);
            int z0 = Mathf.FloorToInt(p.z);
            float tx = Shoulder(p.x - x0);
            float ty = Shoulder(p.y - y0);
            float tz = Shoulder(p.z - z0);

            float x00 = Mathf.Lerp(Hash(x0, y0, z0, seed), Hash(x0 + 1, y0, z0, seed), tx);
            float x10 = Mathf.Lerp(Hash(x0, y0 + 1, z0, seed), Hash(x0 + 1, y0 + 1, z0, seed), tx);
            float x01 = Mathf.Lerp(Hash(x0, y0, z0 + 1, seed), Hash(x0 + 1, y0, z0 + 1, seed), tx);
            float x11 = Mathf.Lerp(Hash(x0, y0 + 1, z0 + 1, seed), Hash(x0 + 1, y0 + 1, z0 + 1, seed), tx);
            float y0v = Mathf.Lerp(x00, x10, ty);
            float y1v = Mathf.Lerp(x01, x11, ty);
            return Mathf.Lerp(y0v, y1v, tz);
        }

        static float Shoulder(float t)
        {
            if (t < 0.18f)
                return 0f;
            if (t > 0.82f)
                return 1f;
            return (t - 0.18f) / 0.64f;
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
    public sealed class CaveDensityField : IDensitySource
    {
        struct Segment
        {
            public Vector3 a;
            public Vector3 b;
            public Vector3 ab;
            public float abLenSq;
            public float radiusA;
            public float radiusB;
            public bool chamberA;
            public bool chamberB;
            public float reachSq;
            public Bounds bounds;
        }

        readonly CaveProfile _profile;
        readonly Segment[] _segments;
        readonly int _seed;
        readonly float _noiseLimit;
        readonly Vector3 _endAnchor;
        readonly Vector3 _endForward;
        readonly float _endRadius;
        List<int> _filter;
        readonly List<Vector4> _digs = new List<Vector4>();

        public CaveDensityField(CaveProfile profile, IReadOnlyList<CaveNode> nodes, IReadOnlyList<CaveSegment> segments)
        {
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _seed = profile.seed;
            _noiseLimit = Mathf.Max(0.06f, profile.tunnelRadiusMin * 0.18f);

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
                    chamberA = na.isChamber,
                    chamberB = nb.isChamber,
                    reachSq = reach * reach,
                    bounds = bounds
                });
            }

            _segments = built.ToArray();
            _endAnchor = _segments.Length > 0 ? _segments[0].b : Vector3.zero;
            _endForward = _segments.Length > 0 && _segments[0].abLenSq > 0.0001f ? _segments[0].ab.normalized : Vector3.forward;
            _endRadius = _segments.Length > 0 ? _segments[0].radiusB : 1.8f;
            if (_segments.Length > 0)
            {
                Vector3 mouth = _segments[0].a;
                Vector3 mouthForward = _endForward;
                float farthest = Vector3.Dot(_endAnchor - mouth, mouthForward);
                for (int i = 1; i < _segments.Length; i++)
                {
                    float along = Vector3.Dot(_segments[i].b - mouth, mouthForward);
                    if (along <= farthest)
                        continue;
                    farthest = along;
                    _endAnchor = _segments[i].b;
                    _endRadius = _segments[i].radiusB;
                    if (_segments[i].abLenSq > 0.0001f)
                        _endForward = _segments[i].ab.normalized;
                }
            }
        }

        public int SegmentCount => _segments.Length;

        /// <summary>
        /// Punkte hinter der Eingangsebene. Dort soll kein Fels in den angrenzenden Raum ragen.
        /// </summary>
        public bool IsBehindMouth(Vector3 world)
        {
            if (_segments.Length == 0 || _segments[0].abLenSq < 0.0001f)
                return false;

            Vector3 forward = _segments[0].ab.normalized;
            return Vector3.Dot(world - _segments[0].a, forward) < -0.05f;
        }

        /// <summary>
        /// Beschränkt die nächste Abfrage auf Segmente, die den Chunk berühren.
        /// </summary>
        public void SetSegmentFilter(List<int> filter)
        {
            _filter = filter;
        }

        public void SetDigs(IList<Vector4> digs)
        {
            _digs.Clear();
            if (digs == null)
                return;

            for (int i = 0; i < digs.Count; i++)
                _digs.Add(digs[i]);
        }

        public bool IntersectsDig(Bounds area)
        {
            for (int i = 0; i < _digs.Count; i++)
            {
                Vector4 dig = _digs[i];
                Vector3 center = new Vector3(dig.x, dig.y, dig.z);
                Vector3 closest = center;
                closest.x = Mathf.Clamp(closest.x, area.min.x, area.max.x);
                closest.y = Mathf.Clamp(closest.y, area.min.y, area.max.y);
                closest.z = Mathf.Clamp(closest.z, area.min.z, area.max.z);
                if ((closest - center).sqrMagnitude <= dig.w * dig.w)
                    return true;
            }

            return false;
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
            float density = SampleUndug(p);
            for (int i = 0; i < _digs.Count; i++)
            {
                Vector4 dig = _digs[i];
                float carved = (p - new Vector3(dig.x, dig.y, dig.z)).magnitude - dig.w;
                if (carved < density)
                    density = carved;
            }

            return density;
        }

        float SampleUndug(Vector3 p)
        {
            int count = _filter != null ? _filter.Count : _segments.Length;
            if (count == 0)
                return 8f;

            float best = float.MaxValue;
            float second = float.MaxValue;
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
                float chamber = 0f;
                if (seg.chamberA)
                    chamber = Mathf.Max(chamber, 1f - t);
                if (seg.chamberB)
                    chamber = Mathf.Max(chamber, t);

                Vector3 offset = p - closest;
                float horizontal = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
                float y = offset.y;
                // Stollen: breiter als hoch, lange Kappen statt Kugeln. Kammern nur seitlich aufgeweitet.
                float widthMul = Mathf.Lerp(1.18f, 1.52f, chamber);
                float crownMul = Mathf.Lerp(0.9f, 1.08f, chamber);
                float depth = Mathf.Clamp01((-y) / Mathf.Max(radius, 0.001f));
                float floorScale = y < 0f ? Mathf.Lerp(1f, _profile.floorFlatten, depth * depth) : 1f;
                float hx = horizontal / widthMul;
                float hy = y >= 0f ? y / crownMul : y * floorScale;
                float warped = Mathf.Sqrt(hx * hx + hy * hy) - radius;
                if (warped < best)
                {
                    second = best;
                    best = warped;
                    bestRadius = radius;
                    bestY = y;
                }
                else if (warped < second)
                {
                    second = warped;
                }
            }

            if (best == float.MaxValue)
                return 8f;

            if (_segments.Length > 0 && _segments[0].abLenSq > 0.0001f)
            {
                Segment mouth = _segments[0];
                Vector3 forward = mouth.ab.normalized;
                Vector3 rel = p - mouth.a;
                float along = Vector3.Dot(rel, forward);
                if (along < 5.4f)
                {
                    Vector3 side = rel - forward * along;
                    float horizontal = Mathf.Sqrt(side.x * side.x + side.z * side.z);
                    float openingWidth = mouth.radiusA * 1.12f;
                    float floorY = -FloorDrop(mouth.radiusA);
                    float naturalCrown = mouth.radiusA * 0.9f;
                    // Die ersten Meter hinter der Tür bleiben so hoch wie der Türdurchgang, danach läuft die Kappe auf die normale Firsthöhe aus.
                    float fade = along <= 3.4f ? 1f : Mathf.Clamp01((5.4f - along) / 2f);
                    float ceilingY = Mathf.Lerp(naturalCrown, Mathf.Max(naturalCrown, 2.7f), fade);
                    bool insideOpening = horizontal < openingWidth && side.y > floorY - 0.02f && side.y < ceilingY;
                    if (along < 0.2f)
                        return insideOpening ? -1.5f : Mathf.Max(best, 1.25f);
                    if (insideOpening && side.y > naturalCrown - 0.08f)
                        return -1.2f;
                }

                Vector3 endRel = p - _endAnchor;
                float endAlong = Vector3.Dot(endRel, _endForward);
                if (endAlong > -0.85f)
                {
                    Vector3 endSide = endRel - _endForward * endAlong;
                    float endHorizontal = Mathf.Sqrt(endSide.x * endSide.x + endSide.z * endSide.z);
                    float endFloor = -FloorDrop(_endRadius) - 0.45f;
                    float endCeiling = _endRadius * 1.15f;
                    if (endHorizontal < _endRadius * 1.45f && endSide.y > endFloor && endSide.y < endCeiling)
                        return 2.4f;
                }
            }

            // Dünne Scheidewände zwischen zwei Stollen auf mindestens ~0.7 m Fels aufdicken.
            if (best > 0f && second < 0.85f)
            {
                float thickness = best + second;
                if (thickness < 0.7f)
                    best += (0.7f - thickness) * 0.5f;
            }

            float floorBand = Mathf.Clamp01((-bestY) / Mathf.Max(bestRadius, 0.001f));
            float macro = CaveNoise.Signed(p * _profile.macroFrequency, _seed + 11) * _profile.macroAmplitude;
            float strata = Strata(p) * _profile.mesoAmplitude;
            float chip = 1f - Mathf.Abs(CaveNoise.Faceted(p * (_profile.microFrequency * 1.7f), _seed + 515) * 2f - 1f);
            chip = (chip - 0.5f) * _profile.microAmplitude * 2.4f;
            float floor = CaveNoise.Signed(new Vector3(p.x, p.y * 0.35f, p.z) * (_profile.microFrequency * 0.45f), _seed + 17);
            floor *= _profile.floorRoughness * floorBand;

            float noise = Mathf.Clamp(macro + strata + chip + floor, -_noiseLimit, _noiseLimit);
            return best + noise;
        }

        float FloorDrop(float radius)
        {
            float flatten = Mathf.Max(1f, _profile.floorFlatten);
            float drop = radius * 0.65f;
            for (int i = 0; i < 6; i++)
            {
                float depth = Mathf.Clamp01(drop / Mathf.Max(radius, 0.001f));
                float scale = Mathf.Lerp(1f, flatten, depth * depth);
                drop = radius / Mathf.Max(0.25f, scale);
            }

            return drop;
        }

        /// <summary>
        /// Horizontale Felsbänke mit versetzten Störungen. Die Höhe wird quantisiert, damit Terrassenkanten entstehen.
        /// </summary>
        float Strata(Vector3 p)
        {
            const float bed = 0.62f;
            float layer = Mathf.Floor(p.y / bed);
            float fault = CaveNoise.Faceted(new Vector3(p.x * 0.16f, 0f, p.z * 0.16f), _seed + 44);
            float shifted = layer + Mathf.Round((fault * 2f - 1f) * 1f);
            float band = CaveNoise.Faceted(new Vector3(p.x * 0.38f, shifted * 0.17f, p.z * 0.38f), _seed + 808) * 2f - 1f;
            float frac = p.y / bed - layer;
            float lip = (frac < 0.14f || frac > 0.88f) ? 0.35f : 0f;
            return band * (1f + lip);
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
