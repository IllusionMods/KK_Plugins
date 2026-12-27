using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static void Prune(DynamicBone db)
        {
            if (db == null) return;
            try { PruneForeignParticles(db); }
            catch (Exception) { }
        }

        private static bool IsDescendantOrSelf(Transform t, Transform root)
        {
            for (int i = 0; i < 64 && t != null; i++)
            {
                if (ReferenceEquals(t, root)) return true;
                t = t.parent;
            }
            return false;
        }

        private static Component FindAcc(Transform t)
        {
            for (int i = 0; i < 64 && t != null; i++)
            {
                var acc = t.GetComponent<ChaAccessoryComponent>();
                if (acc != null) return acc;
                t = t.parent;
            }
            return null;
        }

        private static bool PruneForeignParticles(DynamicBone db)
        {
            Type dbType = db.GetType();
            Type particleType = dbType.GetNestedType("Particle", F);
            if (particleType == null) return false;
            FieldInfo pf = dbType.GetField("m_Particles", F);
            FieldInfo rf = dbType.GetField("m_Root", F) ?? dbType.GetField("Root", F);
            FieldInfo tf = particleType.GetField("m_Transform", F);
            FieldInfo pif = particleType.GetField("m_ParentIndex", F);
            if (pf == null || rf == null || tf == null || pif == null) return false;

            IList parts = pf.GetValue(db) as IList;
            Transform root = rf.GetValue(db) as Transform;
            if (parts == null || root == null || parts.Count < 2) return false;

            Component selfAcc = FindAcc(db.transform);
            int n = parts.Count;
            bool[] drop = new bool[n];
            int dropCount = 0;
            for (int i = 0; i < n; i++)
            {
                object p = parts[i];
                if (p == null) continue;
                Transform tr = tf.GetValue(p) as Transform;
                if (tr == null || !IsDescendantOrSelf(tr, root)) { drop[i] = true; dropCount++; continue; }
                if (selfAcc != null)
                {
                    Component owner = FindAcc(tr);
                    if (owner != null && !ReferenceEquals(owner, selfAcc)) { drop[i] = true; dropCount++; }
                }
            }
            if (dropCount == 0 || dropCount >= n) return false;

            int[] map = new int[n];
            var kept = new List<object>(n - dropCount);
            for (int i = 0; i < n; i++)
            {
                if (drop[i]) { map[i] = -1; continue; }
                map[i] = kept.Count;
                kept.Add(parts[i]);
            }
            for (int k = 0; k < kept.Count; k++)
            {
                int old = (int)pif.GetValue(kept[k]);
                pif.SetValue(kept[k], old >= 0 && old < n ? map[old] : -1);
            }
            parts.Clear();
            for (int k = 0; k < kept.Count; k++) parts.Add(kept[k]);
            return true;
        }
    }
}
