using System;
using System.Collections.Generic;
using UnityEngine;

namespace KK_Plugins.DynamicBoneEditor
{
    /// <summary>
    /// Removes particles that belong to a different ChaAccessoryComponent after SetupParticles.
    /// Called once from LateUpdate right after SetupParticles (event-driven, no polling).
    /// Fixes the 5 -> 27 particle chain inflation when AAAPK/A12 reparents accessories
    /// into a parent accessory's m_Root subtree before DBE rebuilds the chain.
    /// </summary>
    internal static class ParticleChainIntegrity
    {
        public static void Prune(DynamicBone db)
        {
            if (db == null) return;
            try
            {
                PruneForeignParticles(db);
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning("Failed to prune foreign dynamic bone particles: " + ex);
            }
        }

        private static bool IsDescendantOrSelf(Transform t, Transform root)
        {
            while (t != null)
            {
                if (ReferenceEquals(t, root)) return true;
                t = t.parent;
            }
            return false;
        }

        private static Component FindAcc(Transform t)
        {
            if (t == null) return null;
            // ChaAccessoryComponent exists only in Koikatu, while this shared core is
            // compiled for all games, so match by component name at runtime.
            // GetComponentInParent<T>(bool) is not available in Unity 5.6 (KK), but
            // GetComponentsInParent<T>(true) is and returns the closest component first.
            var comps = t.GetComponentsInParent<Component>(true);
            for (int i = 0; i < comps.Length; i++)
                if (comps[i] != null && comps[i].GetType().Name == "ChaAccessoryComponent")
                    return comps[i];
            return null;
        }

        private static bool PruneForeignParticles(DynamicBone db)
        {
            var parts = db.m_Particles;
            Transform root = db.m_Root;
            if (parts == null || root == null || parts.Count < 2) return false;

            var selfAcc = FindAcc(db.transform);
            int n = parts.Count;
            bool[] drop = new bool[n];
            int dropCount = 0;
            for (int i = 0; i < n; i++)
            {
                var p = parts[i];
                if (p == null) continue;
                Transform tr = p.m_Transform;
                if (tr == null || !IsDescendantOrSelf(tr, root)) { drop[i] = true; dropCount++; continue; }
                if (selfAcc != null)
                {
                    var owner = FindAcc(tr);
                    if (owner != null && !ReferenceEquals(owner, selfAcc)) { drop[i] = true; dropCount++; }
                }
            }
            if (dropCount == 0 || dropCount >= n) return false;

            int[] map = new int[n];
            var kept = new List<DynamicBone.Particle>(n - dropCount);
            for (int i = 0; i < n; i++)
            {
                if (drop[i]) { map[i] = -1; continue; }
                map[i] = kept.Count;
                kept.Add(parts[i]);
            }
            foreach (var p in kept)
            {
                int old = p.m_ParentIndex;
                p.m_ParentIndex = old >= 0 && old < n ? map[old] : -1;
            }
            parts.Clear();
            parts.AddRange(kept);
            return true;
        }
    }
}
