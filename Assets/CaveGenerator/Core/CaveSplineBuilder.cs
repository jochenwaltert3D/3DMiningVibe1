using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveSystem
{
    /// <summary>
    /// Ein Punkt auf dem Höhlenpfad. Positionen liegen im lokalen Raum des Generators.
    /// </summary>
    [Serializable]
    public struct CaveNode
    {
        public Vector3 position;
        public float radius;
        public bool isChamber;

        public CaveNode(Vector3 position, float radius, bool isChamber)
        {
            this.position = position;
            this.radius = radius;
            this.isChamber = isChamber;
        }
    }

    /// <summary>
    /// Verbindung zweier Knoten. Seitenarme sind eigene Segmentfolgen und hängen nicht am Pfadende.
    /// </summary>
    [Serializable]
    public struct CaveSegment
    {
        public int from;
        public int to;

        public CaveSegment(int from, int to)
        {
            this.from = from;
            this.to = to;
        }
    }

    /// <summary>
    /// Baut deterministisch einen Hauptpfad mit Kammern und optionalen Seitenarmen.
    /// </summary>
    public static class CaveSplineBuilder
    {
        struct BranchSpawn
        {
            public int nodeIndex;
            public float yaw;
            public float pitch;
            public float length;
        }

        public static List<CaveNode> Build(CaveProfile profile, List<CaveSegment> segments)
        {
            if (segments == null)
                throw new ArgumentNullException(nameof(segments));

            segments.Clear();
            var nodes = new List<CaveNode>(128);
            if (profile == null)
                return nodes;

            var rng = new System.Random(profile.seed);
            // Der Eingang zeigt lokal nach +Z. Der Generator wird so gedreht, dass +Z aus dem Raum führt.
            BuildPath(profile, rng, nodes, segments, Vector3.zero, 0f, 0f, profile.caveLength, depth: 0, attachIndex: -1, placeChambers: true);
            return nodes;
        }

        static void BuildPath(
            CaveProfile profile,
            System.Random rng,
            List<CaveNode> nodes,
            List<CaveSegment> segments,
            Vector3 origin,
            float yaw,
            float pitch,
            float length,
            int depth,
            int attachIndex,
            bool placeChambers)
        {
            float spacing = Mathf.Max(1f, profile.nodeSpacing);
            int count = Mathf.Max(2, Mathf.RoundToInt(length / spacing));
            int[] chamberCenters = placeChambers ? PlaceChambers(profile.chamberCount, count) : Array.Empty<int>();

            float radius = Mathf.Lerp(profile.tunnelRadiusMin, profile.tunnelRadiusMax, 0.55f);
            if (attachIndex >= 0 && attachIndex < nodes.Count)
                radius = Mathf.Max(profile.tunnelRadiusMin, nodes[attachIndex].radius / Mathf.Max(1f, profile.chamberRadiusMultiplier));

            float yawVelocity = 0f;
            float pitchVelocity = 0f;
            int previous = attachIndex;
            Vector3 position = attachIndex >= 0 ? nodes[attachIndex].position : origin;
            var spawns = new List<BranchSpawn>();

            for (int step = 0; step < count; step++)
            {
                bool placeAnchor = attachIndex < 0 && step == 0;
                bool straightLead = attachIndex < 0 && depth == 0 && step > 0 && step <= 6;
                if (!placeAnchor)
                {
                    if (straightLead)
                    {
                        pitch = 0f;
                        yawVelocity = 0f;
                        pitchVelocity = 0f;
                        position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * spacing;
                    }
                    else
                    {
                        Advance(profile, rng, ref yaw, ref pitch, ref yawVelocity, ref pitchVelocity, ref position, spacing);
                    }

                    radius = WalkRadius(profile, rng, radius);
                }

                int ordinal = attachIndex >= 0 ? step + 1 : step;
                float boost = straightLead || ordinal < 4 ? 1f : ChamberBoost(profile, ordinal, count, chamberCenters);
                float nodeRadius = Mathf.Clamp(radius * boost, profile.tunnelRadiusMin, profile.tunnelRadiusMax * profile.chamberRadiusMultiplier);
                bool isChamber = boost > 1f + (profile.chamberRadiusMultiplier - 1f) * 0.72f;

                int fromIndex = previous;
                int index = nodes.Count;
                nodes.Add(new CaveNode(position, nodeRadius, isChamber));
                if (!placeAnchor && fromIndex >= 0)
                    segments.Add(new CaveSegment(fromIndex, index));

                previous = index;

                if (depth < profile.maxBranchDepth && !isChamber && ordinal > 2 && ordinal < count - 2)
                    TryQueueBranch(profile, rng, nodes, fromIndex, index, ref spawns, length);
            }

            int minGap = Mathf.Max(3, Mathf.CeilToInt(10f / spacing));
            int lastSpawnOrdinal = -1000;
            for (int i = 0; i < spawns.Count; i++)
            {
                if (spawns[i].nodeIndex - lastSpawnOrdinal < minGap)
                    continue;

                lastSpawnOrdinal = spawns[i].nodeIndex;
                BuildPath(
                    profile,
                    rng,
                    nodes,
                    segments,
                    nodes[spawns[i].nodeIndex].position,
                    spawns[i].yaw,
                    spawns[i].pitch,
                    spawns[i].length,
                    depth + 1,
                    spawns[i].nodeIndex,
                    placeChambers: false);
            }
        }

        static int[] PlaceChambers(int chamberCount, int nodeCount)
        {
            int count = Mathf.Clamp(chamberCount, 0, nodeCount);
            if (count == 0 || nodeCount < 4)
                return Array.Empty<int>();

            var centers = new int[count];
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) / count;
                centers[i] = Mathf.Clamp(Mathf.RoundToInt(u * (nodeCount - 1)), 1, nodeCount - 2);
            }

            return centers;
        }

        static float ChamberBoost(CaveProfile profile, int ordinal, int nodeCount, int[] centers)
        {
            if (centers == null || centers.Length == 0)
                return 1f;

            float best = 0f;
            float reach = 1.4f;
            for (int i = 0; i < centers.Length; i++)
            {
                float t = Mathf.Clamp01(1f - Mathf.Abs(ordinal - centers[i]) / reach);
                float smooth = t * t * (3f - 2f * t);
                if (smooth > best)
                    best = smooth;
            }

            return Mathf.Lerp(1f, profile.chamberRadiusMultiplier, best);
        }

        static void Advance(
            CaveProfile profile,
            System.Random rng,
            ref float yaw,
            ref float pitch,
            ref float yawVelocity,
            ref float pitchVelocity,
            ref Vector3 position,
            float spacing)
        {
            float bend = Mathf.Lerp(4f, 22f, Mathf.Clamp01(profile.macroCurvature));
            yawVelocity = yawVelocity * 0.93f + Signed(rng) * bend * 0.55f;
            pitchVelocity = pitchVelocity * 0.9f + Signed(rng) * bend * 0.1f - pitch * 0.2f;
            yaw += yawVelocity * 0.18f;
            pitch = Mathf.Clamp(pitch + pitchVelocity * 0.14f, -7f, 8f);

            Vector3 direction = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            position += direction * spacing;
        }

        static float WalkRadius(CaveProfile profile, System.Random rng, float radius)
        {
            radius += Signed(rng) * (profile.tunnelRadiusMax - profile.tunnelRadiusMin) * 0.18f;
            return Mathf.Clamp(radius, profile.tunnelRadiusMin, profile.tunnelRadiusMax);
        }

        static void TryQueueBranch(
            CaveProfile profile,
            System.Random rng,
            List<CaveNode> nodes,
            int fromIndex,
            int nodeIndex,
            ref List<BranchSpawn> spawns,
            float parentLength)
        {
            if (rng.NextDouble() > profile.branchProbability)
                return;

            Vector3 forward = Vector3.forward;
            if (fromIndex >= 0)
                forward = nodes[nodeIndex].position - nodes[fromIndex].position;
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            forward.Normalize();

            float parentYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            float yaw = parentYaw + side * Mathf.Lerp(70f, 110f, (float)rng.NextDouble());
            float pitch = Mathf.Clamp(Signed(rng) * 8f, -10f, 10f);
            float length = Mathf.Max(profile.nodeSpacing * 4f, parentLength * profile.branchLengthFactor);

            spawns.Add(new BranchSpawn
            {
                nodeIndex = nodeIndex,
                yaw = yaw,
                pitch = pitch,
                length = length
            });
        }

        static float Signed(System.Random rng)
        {
            return (float)(rng.NextDouble() * 2.0 - 1.0);
        }
    }
}
