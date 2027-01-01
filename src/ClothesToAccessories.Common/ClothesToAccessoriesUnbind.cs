// Per-accessory "Unbind ClothesToAccessories" toggle built into ClothesToAccessories.
//
// This plugin only provides the mechanism: the Maker toggle, extended-data I/O on
// accessory slots, and per-slot filtering in SetActiveControls.
// The setting lives on ChaFileCoordinate.accessory.parts[slot] as extended data
//   - Saved/loaded automatically with character and coordinate cards;
//   - Follows accessory copy/transfer because the game assigns PartsInfo references;
//   - Fully independent for every coordinate and slot, no session-wide override table.
//
// Deriving the initial toggle state from legacy WTF / AccStateSyncCompat data is in a separate migration plugin.

using BepInEx;
using BepInEx.Logging;
using ExtensibleSaveFormat;
using HarmonyLib;
using KKAPI;
using KKAPI.Chara;
using KKAPI.Maker;
using KKAPI.Maker.UI;
using MessagePack;
using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UniRx;
using UnityEngine;

namespace KK_Plugins
{
    internal static class UnbindFeature
    {
        internal const string ExtDataId = ClothesToAccessoriesPlugin.GUID;
        private const string KeyUnbind = "unbind";
        private const int DataVersion = 1;

        private static ManualLogSource _logger;
        private static BaseUnityPlugin _plugin;
        private static MakerToggle _toggle;
        private static bool _makerLoaded;
        private static bool _syncingUi;
        private static float _lastCheck;
        private static int _deferredSync;

        private static PropertyInfo _cusAcsCmpProp;
        private static FieldInfo _cusAcsCmpField;

        private struct CacheEntry
        {
            public HashSet<int> Unbound;
            public float Time;
        }
        // Short TTL so a migration plugin writing PartsInfo extended data takes effect without coupling
        private static readonly Dictionary<ChaControl, CacheEntry> _cache =
            new Dictionary<ChaControl, CacheEntry>();
        private static readonly Dictionary<object, int> _adapterSlots = new Dictionary<object, int>();

        internal static void Initialize(BaseUnityPlugin plugin, Harmony harmony)
        {
            _logger = ClothesToAccessoriesPlugin.Logger;
            _plugin = plugin;

            try
            {
                _cusAcsCmpProp = AccessTools.Property(typeof(ChaInfo), "cusAcsCmp");
                if (_cusAcsCmpProp == null)
                    _cusAcsCmpField = AccessTools.Field(typeof(ChaInfo), "cusAcsCmp")
                                      ?? AccessTools.Field(typeof(ChaControl), "cusAcsCmp");
            }
            catch (Exception ex) { _logger.LogWarning("[CTA Unbind] ChaInfo.cusAcsCmp not found: " + ex.Message); }

            // Refresh toggle visibility and value after changing coordinates
            try
            {
                MethodInfo coc = typeof(ChaControl).GetMethod("ChangeCoordinateType", AccessTools.all,
                    null, new[] { typeof(ChaFileDefine.CoordinateType), typeof(bool) }, null);
                if (coc != null)
                    harmony.Patch(coc, null, new HarmonyMethod(typeof(UnbindFeature), nameof(ChangeCoordinateType_Postfix)));
            }
            catch (Exception ex) { _logger.LogWarning("[CTA Unbind] ChangeCoordinateType patch failed: " + ex.Message); }

            // Refresh toggle visibility after KKAPI updates the accessory window controls
            try
            {
                Type mic = AccessTools.TypeByName("KKAPI.Maker.MakerInterfaceCreator");
                MethodInfo micM = mic != null ? AccessTools.Method(mic, "AutomaticAccessoryControlVisibility") : null;
                if (micM != null)
                    harmony.Patch(micM, null, new HarmonyMethod(typeof(UnbindFeature), nameof(Visibility_Postfix)));
            }
            catch (Exception ex) { _logger.LogWarning("[CTA Unbind] visibility patch failed: " + ex.Message); }

            MakerAPI.RegisterCustomSubCategories += OnRegisterCustomSubCategories;
            MakerAPI.MakerFinishedLoading += OnMakerFinishedLoading;
            MakerAPI.MakerExiting += OnMakerExiting;
            MakerAPI.ReloadCustomInterface += OnReloadCustomInterface;
            MakerAPI.AccessoryContolVisibility += OnAccessoryWindowVisibility;
            AccessoriesApi.SelectedMakerAccSlotChanged += OnSelectedSlotChanged;
            AccessoriesApi.AccessoryKindChanged += OnSelectedSlotChanged;
            AccessoriesApi.AccessoriesCopied += OnAccessoriesCopied;
            AccessoriesApi.AccessoryTransferred += OnAccessoryTransferred;

            _logger.LogInfo("[CTA Unbind] enabled (" + ExtDataId + " v" + DataVersion + ", per accessory)");
        }

        // ------------------------------------------------------ Maker UI

        private static void OnRegisterCustomSubCategories(object sender, RegisterSubCategoriesEvent e)
        {
            try
            {
                if (_toggle != null) return;
                if (_plugin == null) return;
                _toggle = new MakerToggle(new MakerCategory(null, null), "Unbind ClothesToAccessories", false, _plugin);
                MakerAPI.AddAccessoryWindowControl<MakerToggle>(_toggle, true);
                ObservableExtensions.Subscribe<bool>(_toggle.ValueChanged, new Action<bool>(OnToggleChanged));
                _logger.LogInfo("[CTA Unbind] Maker UI registered");
            }
            catch (Exception ex) { _logger.LogWarning("[CTA Unbind] Maker UI registration failed: " + ex.Message); }
        }

        private static void OnMakerFinishedLoading(object sender, EventArgs e)
        {
            _makerLoaded = true;
            Invalidate(null);
            SyncToggle("maker loaded");
        }

        private static void OnMakerExiting(object sender, EventArgs e)
        {
            _makerLoaded = false;
            _syncingUi = false;
            _deferredSync = 0;
            _lastCheck = 0f;
            Invalidate(null);
            _adapterSlots.Clear();
        }

        /// <summary>Single refresh point after loading a character/coordinate card: KKAPI reloads accessory window controls after all controller events.</summary>
        private static void OnReloadCustomInterface(object sender, EventArgs e)
        {
            if (!MakerAPI.InsideAndLoaded) return;
            Invalidate(null);
            SyncToggle("interface reloaded");
            _deferredSync = 2;   // KKAPI: custom controls may only be ready on the next frame after a reload
        }

        /// <summary>Deferred frame sync and fallback correction for control-rebuild timing and same-frame migration writes.</summary>
        internal static void Tick()
        {
            if (!_makerLoaded || !MakerAPI.InsideAndLoaded) return;
            if (_deferredSync > 0)
            {
                _deferredSync--;
                if (_deferredSync == 0)
                {
                    Invalidate(null);
                    SyncToggle("reload deferred");
                }
                return;
            }
            // Periodic forced UI sync races with user toggles and causes the checkbox to
            // snap back to the stored value; only the deferred reload sync is needed.
        }

        /// <summary>Refresh only when the displayed value differs from the slot data to avoid log spam on frequent visibility events.</summary>
        private static void SyncValueIfChanged(string reason)
        {
            if (_toggle == null || !_toggle.Exists) return;
            GameObject go = _toggle.ControlObject;
            if (go == null || !go.activeSelf) return;
            ChaControl cha = MakerAPI.GetCharacterControl();
            if (cha == null) return;
            int slot = AccessoriesApi.SelectedMakerAccSlot;
            bool decision = false;
            bool value = slot >= 0 &&
                         HasUnbindDecision(GetCoordinate(cha, CurrentCoord(cha)), slot, out decision) && decision;
            if (_toggle.Value != value) SyncToggle(reason);
        }

        private static void OnAccessoryWindowVisibility(object sender, AccessoryContolVisibilityArgs e)
        {
            ApplySlotVisibility();
            SyncValueIfChanged("visibility refresh");
        }

        private static void OnSelectedSlotChanged(object sender, AccessorySlotEventArgs e)
        {
            ApplySlotVisibility();
            SyncToggle("slot changed");
        }

        private static void OnAccessoriesCopied(object sender, AccessoryCopyEventArgs e)
        {
            Invalidate(null);
            int n = 0;
            if (e != null && e.CopiedSlotIndexes != null)
                foreach (int ignored in e.CopiedSlotIndexes) n++;
            _logger.LogInfo("[CTA Unbind] AccessoriesCopied: " + n + " slot(s), coord " +
                           (e != null ? (int)e.CopySource : -1) + " -> " + (e != null ? (int)e.CopyDestination : -1) +
                           " (accessory data follows PartsInfo)");
            SyncToggle("accessories copied");
        }

        private static void OnAccessoryTransferred(object sender, AccessoryTransferEventArgs e)
        {
            Invalidate(null);
            _logger.LogInfo("[CTA Unbind] AccessoryTransferred: slot " +
                           (e != null ? e.SourceSlotIndex : -1) + " -> " + (e != null ? e.DestinationSlotIndex : -1) +
                           " (accessory data follows PartsInfo)");
            SyncToggle("accessory transferred");
        }

        private static void ApplySlotVisibility()
        {
            if (_toggle == null || !_toggle.Exists) return;
            int slot = AccessoriesApi.SelectedMakerAccSlot;
            bool show = _makerLoaded && IsCtaSlot(MakerAPI.GetCharacterControl(), slot);
            foreach (GameObject o in _toggle.ControlObjects)
            {
                if (o == null) continue;
                if (o.activeSelf != show) o.SetActive(show);
            }
        }

        private static void SyncToggle(string reason)
        {
            ChaControl cha = MakerAPI.GetCharacterControl();
            if (cha == null) return;
            int slot = AccessoriesApi.SelectedMakerAccSlot;
            bool decision = false;
            bool hasDecision = slot >= 0 &&
                               HasUnbindDecision(GetCoordinate(cha, CurrentCoord(cha)), slot, out decision);
            bool value = hasDecision && decision;
            if (_toggle != null)
            {
                _syncingUi = true;
                try { _toggle.SetValue(value, false); }
                catch (Exception) { }
                _syncingUi = false;
            }
            _logger.LogInfo("[CTA Unbind] " + reason + " coord=" + CurrentCoord(cha) + " slot=" + slot +
                           ", unbind = " + value +
                           (hasDecision ? (value ? " (persisted true)" : " (persisted false)") : " (default)"));
            ApplySlotVisibility();
        }

        private static void OnToggleChanged(bool value)
        {
            if (_syncingUi || !_makerLoaded) return;
            int slot = AccessoriesApi.SelectedMakerAccSlot;
            ChaControl cha = MakerAPI.GetCharacterControl();
            if (cha == null || slot < 0) return;
            int coord = CurrentCoord(cha);
            WriteUnbindDecision(cha, coord, slot, value);
            Invalidate(cha);
            // Force immediate CTA visibility recomputation on the next frame and drop any
            // stale adapter->slot mappings so the toggle takes effect right away.
            cha.updateShape = true;
            _logger.LogInfo("[CTA Unbind] toggle coord=" + coord + " slot=" + slot +
                           ": unbind = " + value + " (saved on accessory)");
        }

        // ------------------------------------------------------ Per-slot check (called by SetActiveControls)

        internal static bool IsAdapterUnbound(ClothesToAccessoriesAdapter adapter)
        {
            try
            {
                if (adapter == null) return false;
                int slot = SlotOfAdapter(adapter);
                return slot >= 0 && IsSlotUnbound(adapter.Owner, slot);
            }
            catch (Exception) { return false; }
        }

        internal static bool IsSlotUnbound(ChaControl cha, int slot)
        {
            if (cha == null || slot < 0) return false;
            CacheEntry entry;
            if (_cache.TryGetValue(cha, out entry) && Time.unscaledTime - entry.Time < 0.5f)
                return entry.Unbound.Contains(slot);

            HashSet<int> unbound = new HashSet<int>();
            ChaFileCoordinate coordinate = GetCoordinate(cha, CurrentCoord(cha));
            if (coordinate != null && coordinate.accessory != null && coordinate.accessory.parts != null)
            {
                for (int i = 0; i < coordinate.accessory.parts.Length; i++)
                {
                    bool value;
                    if (HasUnbindDecision(coordinate, i, out value) && value) unbound.Add(i);
                }
            }
            _cache[cha] = new CacheEntry { Unbound = unbound, Time = Time.unscaledTime };
            return unbound.Contains(slot);
        }

        internal static bool IsCtaSlot(ChaControl cha, int slot)
        {
            if (cha == null || slot < 0 || _cusAcsCmpProp == null && _cusAcsCmpField == null) return false;
            try
            {
                Array arr = _cusAcsCmpProp != null
                    ? _cusAcsCmpProp.GetValue(cha, null) as Array
                    : _cusAcsCmpField.GetValue(cha) as Array;
                Component cmp = arr != null && slot < arr.Length ? arr.GetValue(slot) as Component : null;
                return cmp != null && cmp.GetComponent<ClothesToAccessoriesAdapter>() != null;
            }
            catch (Exception) { return false; }
        }

        private static int SlotOfAdapter(ClothesToAccessoriesAdapter adapter)
        {
            if (adapter == null) return -1;
            int s;
            if (_adapterSlots.TryGetValue(adapter, out s)) return s;
            s = -1;
            try
            {
                ChaControl cha = adapter.Owner;
                ChaAccessoryComponent acc = adapter.AccessoryComponent;
                Array arr = cha == null ? null : (_cusAcsCmpProp != null
                    ? _cusAcsCmpProp.GetValue(cha, null) as Array
                    : _cusAcsCmpField.GetValue(cha) as Array);
                if (arr != null && acc != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        // Unity overloads Object.==; ReferenceEquals can fail for distinct managed
                        // wrappers referring to the same native object.
                        if ((UnityEngine.Object)arr.GetValue(i) == (UnityEngine.Object)acc) { s = i; break; }
                    }
                }
            }
            catch (Exception) { }
            if (s >= 0)
            {
                if (_adapterSlots.Count > 1024) _adapterSlots.Clear();
                _adapterSlots[adapter] = s;
            }
            return s;
        }

        internal static int CurrentCoord(ChaControl cha)
        {
            return cha != null && cha.fileStatus != null ? cha.fileStatus.coordinateType : 0;
        }

        private static void Invalidate(ChaControl cha)
        {
            if (cha == null) _cache.Clear();
            else _cache.Remove(cha);
            _adapterSlots.Clear();
        }

        private static void ChangeCoordinateType_Postfix(ChaControl __instance)
        {
            try
            {
                if (!MakerAPI.InsideMaker) return;
                ChaControl cha = MakerAPI.GetCharacterControl();
                if (cha == null || !ReferenceEquals(cha, __instance)) return;
                Invalidate(cha);
                SyncToggle("coord changed");
            }
            catch (Exception) { }
        }

        private static void Visibility_Postfix(bool __0)
        {
            try { ApplySlotVisibility(); }
            catch (Exception) { }
        }

        // ------------------------------------------------------ Accessory slot extended data

        private static ChaFileCoordinate GetCoordinate(ChaControl cha, int coord)
        {
            if (cha == null || cha.chaFile == null || cha.chaFile.coordinate == null) return null;
            return coord >= 0 && coord < cha.chaFile.coordinate.Length ? cha.chaFile.coordinate[coord] : null;
        }

        private static bool HasUnbindDecision(ChaFileCoordinate coordinate, int slot, out bool value)
        {
            value = false;
            if (coordinate == null || coordinate.accessory == null || coordinate.accessory.parts == null) return false;
            if (slot < 0 || slot >= coordinate.accessory.parts.Length) return false;
            ChaFileAccessory.PartsInfo part = coordinate.accessory.parts[slot];
            if (part == null) return false;
            PluginData d;
            if (!ExtensibleSaveFormat.Extensions.TryGetExtendedDataById(part, ExtDataId, out d) || d == null || d.data == null) return false;
            object o;
            if (!d.data.TryGetValue(KeyUnbind, out o) || o == null) return false;
            byte[] bytes = o as byte[];
            if (bytes != null && bytes.Length > 0)
            {
                try { value = MessagePackSerializer.Deserialize<bool>(bytes); return true; }
                catch (Exception) { return false; }
            }
            if (o is bool) { value = (bool)o; return true; }
            return false;
        }

        private static void WriteUnbindDecision(ChaControl cha, int coord, int slot, bool value)
        {
            ChaFileCoordinate coordinate = GetCoordinate(cha, coord);
            if (coordinate == null || coordinate.accessory == null || coordinate.accessory.parts == null) return;
            if (slot < 0 || slot >= coordinate.accessory.parts.Length) return;
            ChaFileAccessory.PartsInfo part = coordinate.accessory.parts[slot];
            if (part == null) return;
            PluginData d = new PluginData { version = DataVersion };
            d.data[KeyUnbind] = MessagePackSerializer.Serialize(value);
            ExtensibleSaveFormat.Extensions.SetExtendedDataById(part, ExtDataId, d);
        }
    }
}
