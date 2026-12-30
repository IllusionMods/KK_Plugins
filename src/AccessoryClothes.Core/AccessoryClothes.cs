using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace KK_Plugins
{
    [BepInPlugin(GUID, PluginName, Version)]
    public class AccessoryClothes : BaseUnityPlugin
    {
        public const string GUID = "com.deathweasel.bepinex.accessoryclothes";
        public const string PluginName = "Accessory Clothes";
        public const string PluginNameInternal = Constants.Prefix + "_AccessoryClothes";
        public const string Version = "1.0.4";

        public static new ManualLogSource Logger;

        private void Awake()
        {
            Logger = base.Logger;
            Hooks.InstallHooks();
        }
    }

    /// <summary>
    /// This component is added to the accessory object in order to run all of the necessary logic.
    /// This plugin doesn't do anything other than load this type so that unity can find it when loading accessories.
    /// Assembly name must be the same between games and never change because it's used by unity to figure out where the component attached to the accessory is coming from.
    /// </summary>
    public class ChaAccessoryClothes : MonoBehaviour
    {
        public Transform ArmatureRoot;

        private void Awake()
        {
            //Move the armature outside of the character so these transforms are not found by certain methods that traverse the body hierarchy
            if (ArmatureRoot)
                ArmatureRoot.SetParent(null);
            else
                AccessoryClothes.Logger.LogWarning($"{nameof(ArmatureRoot)} is null for {gameObject.name}");
        }

        private void Start()
        {
            try
            {
                ChaAccessoryComponent chaAccessory = gameObject.GetComponent<ChaAccessoryComponent>();
                var chaControl = gameObject.GetComponentInParent<ChaControl>();
                if (chaAccessory == null || chaControl == null || chaControl.aaWeightsBody == null)
                    return;

#if KK
                // KK darnkess has different enum values for the same names than games without it, so it needs to be obtained dynamically
                var rootBoneKey = (ChaReference.RefObjKey)System.Enum.Parse(typeof(ChaReference.RefObjKey), "A_ROOTBONE");
#else
                var rootBoneKey = ChaReference.RefObjKey.A_ROOTBONE;
#endif
                var objRootBone = chaControl.GetReferenceInfo(rootBoneKey);
                if (objRootBone == null)
                    return;

                //AssignedWeightsAndSetBounds replaces the bones of an object with the body bones
                if (chaAccessory.rendNormal != null)
                {
                    for (var index = 0; index < chaAccessory.rendNormal.Length; index++)
                    {
                        var rend = chaAccessory.rendNormal[index];
                        if (rend != null)
                            chaControl.aaWeightsBody.AssignedWeightsAndSetBounds(rend.gameObject, "cf_j_root", chaControl.bounds, objRootBone.transform);
                    }
                }
            }
            finally
            {
                //Get rid of this since it's no longer needed
                if (ArmatureRoot) Destroy(ArmatureRoot.gameObject);
            }
        }
    }
}
