#if KK || EC || KKS
using ChaCustom;
#elif AI || HS2
using CharaCustom;
using KKAPI.Utilities;
#endif
using MaterialEditorAPI;
using System;
using UnityEngine;
using HarmonyLib;

namespace KK_Plugins.MaterialEditor
{
#if PH
    internal class MakerColorPalette : IMaterialEditorColorPalette
    {
        private int _slot = -1;
        private string _materialName;
        //Normal Maker mode
        private MoveableUI _mui;
        private MoveableUI MUI
        {
            get
            {
                if (_mui != null)
                    return _mui;
                var obj = GameObject.Find("EditScene/Canvas/MoveableRoot/ColorUI");
                return obj != null ? (_mui = obj.GetComponent<MoveableUI>()) : null;
            }
        }
        private MoveableColorCustomUI _movcui;
        private MoveableColorCustomUI MCCUI
        {
            get
            {
                if (_movcui != null)
                    return _movcui;
                var obj = GameObject.Find("EditScene/Canvas/MoveableRoot/ColorUI");
                return obj != null ? (_movcui = obj.GetComponent<MoveableColorCustomUI>()) : null;
            }
        }
        //H-Scene Maker mode
        private readonly H_Scene hscene = UnityEngine.Object.FindObjectOfType<H_Scene>();
        private MoveableUI _mui_h;
        private MoveableUI MUI_H
        {
            get
            {
                if (_mui_h != null)
                    return _mui_h;
                var obj = GameObject.Find("Left Middle Canvas/MoveableRoot/ColorUI");
                return obj != null ? (_mui_h = obj.GetComponent<MoveableUI>()) : null;
            }
        }
        private MoveableColorCustomUI _movcui_h;
        private MoveableColorCustomUI MCCUI_H
        {
            get
            {
                if (_movcui_h != null)
                    return _movcui_h;
                var obj = GameObject.Find("Left Middle Canvas/MoveableRoot/ColorUI");
                return obj != null ? (_movcui_h = obj.GetComponent<MoveableColorCustomUI>()) : null;
            }
        }

        public void Close()
        {
            var mccui_all = (hscene != null) ? MCCUI_H : MCCUI;

            if (mccui_all != null && mccui_all.isOpen)
            {
                mccui_all.Close();
            }
            _slot = -1;
            _materialName = null;
        }

        public bool IsShowing(string title, object data, string materialName)
        {
            var mccui_all = (hscene != null) ? MCCUI_H : MCCUI;
            var mui_all = (hscene != null) ? MUI_H : MUI;

            if (mccui_all == null || mui_all == null || mui_all.title == null)
                return false;

            return
                mccui_all.isOpen
                && mui_all.title.text == title
                && _slot == ((ObjectData)data).Slot
                && _materialName == materialName;
        }

        public void SetColor(Color value)
        {
            var mccui_all = (hscene != null) ? MCCUI_H : MCCUI;
            if (mccui_all != null)
                mccui_all.color = value;
        }

        public void Setup(string title, object data, string materialName, Color color, Action<Color> onChanged, bool useAlpha)
        {
            var mccui_all = (hscene != null) ? MCCUI_H : MCCUI;
            var mui_all = (hscene != null) ? MUI_H : MUI;
            if (mccui_all == null || mui_all == null)
                return;

            mui_all.SetTitle(title);
            mui_all.Open();
            mccui_all.colorPicker.Setup(color, useAlpha, onChanged);

            //* Turning off lists with Thumbnails.
            //MoveableThumbnailSelectUI[] array = UnityEngine.Object.FindObjectsOfType<MoveableThumbnailSelectUI>();
            //for (int i = 0; i < array.Length; i++)
            //{
            //    array[i].Close();
            //}

            _slot = ((ObjectData)data).Slot;
            _materialName = materialName;
        }
    }
#elif KK || EC || KKS
    internal class MakerColorPalette : IMaterialEditorColorPalette
    {
        private int _slot = -1;
        private string _materialName;
        private CvsColor _cvsColor;

        private CvsColor CvsColor
        {
            get
            {
                if (_cvsColor != null)
                    return _cvsColor;
                var obj = GameObject.Find("CustomScene/CustomRoot/FrontUIGroup/CustomUIGroup/CvsColor/Top");
                return obj != null ? (_cvsColor = obj.GetComponent<CvsColor>()) : null;
            }
        }

        public void Close()
        {
            var cvs = CvsColor;
            if (cvs != null && cvs.isOpen)
                cvs.Close();

            _slot = -1;
            _materialName = null;
        }

        public bool IsShowing(string title, object data, string materialName)
        {
            var kind = (CvsColor.ConnectColorKind)title.GetHashCode();
            var cvs = CvsColor;
            if (cvs == null)
                return false;

            return cvs.isOpen
                   && cvs.connectColorKind == kind
                   && _slot == ((ObjectData)data).Slot
                   && _materialName == materialName;
        }

        public void SetColor(Color value)
        {
            var cvs = CvsColor;
            if (cvs != null)
                cvs.SetColor(value);
        }

        public void Setup(string title, object data, string materialName, Color color, Action<Color> onChanged, bool useAlpha)
        {
            var cvs = CvsColor;
            if (cvs == null)
                return;

            var kind = (CvsColor.ConnectColorKind)title.GetHashCode();

            var setup = AccessTools.Method(typeof(CvsColor), nameof(CvsColor.Setup));
            if (setup.GetParameters().Length == 5) //KK, KKS, EC
            {
                setup.Invoke(cvs, new object[] { title, kind, color, onChanged, useAlpha });
            }
            else if (setup.GetParameters().Length == 6) //KK Party
            {
                setup.Invoke(cvs, new object[] { title, kind, color, onChanged, null, useAlpha });
            }

            _slot = ((ObjectData)data).Slot;
            _materialName = materialName;
        }
    }
#elif AI || HS2
    internal class MakerColorPalette : IMaterialEditorColorPalette
    {
        private int _slot = -1;
        private string _materialName;
        private CustomColorSet _set;

        private CustomColorSet ColorSet => _set != null ? _set : (_set = CreateCustomColorSet());

        private CustomColorCtrl ColorCtrl => Singleton<CustomBase>.Instance != null ? Singleton<CustomBase>.Instance.customColorCtrl : null;

        public void Close()
        {
            var ctrl = ColorCtrl;
            if (ctrl != null)
                ctrl.Close();

            _slot = -1;
            _materialName = null;
            if (_set != null && _set.title != null)
                _set.title.text = "";
        }

        public bool IsShowing(string title, object data, string materialName)
        {
            if (_set == null || _set.title == null)
                return false;
            var ctrl = ColorCtrl;
            if (ctrl == null)
                return false;

            return ctrl.isOpen
                   && _set.title.text == title
                   && ctrl.linkCustomColorSet == _set
                   && _slot == ((ObjectData)data).Slot
                   && _materialName == materialName;
        }

        public void SetColor(Color value)
        {
            var ctrl = ColorCtrl;
            var set = ColorSet;
            if (ctrl == null || set == null)
                return;

            ctrl.SetColor(set, value);
        }

        public void Setup(string title, object data, string materialName, Color color, Action<Color> onChanged, bool useAlpha)
        {
            var ctrl = ColorCtrl;
            var set = ColorSet;
            if (ctrl == null || set == null)
                return;

            ctrl.Setup(set, color, onChanged, useAlpha);

            set.title.text = title;

            _slot = ((ObjectData)data).Slot;
            _materialName = materialName;
        }

        private CustomColorSet CreateCustomColorSet()
        {
            var customBase = Singleton<CustomBase>.Instance;
            if (customBase == null)
                return null;
            var template = GameObject.Find("SettingWindow/WinFace/F_Mole/Setting/Setting02/Scroll View/Viewport/Content/ColorSet");
            if (template == null)
                return null;

            var tf = UnityEngine.Object.Instantiate(template, customBase.transform, false);
            var set = tf.GetComponent<CustomColorSet>();

            tf.name = "MaterialEditorColorSet";
            set.title.text = "";
            set.button.onClick.ActuallyRemoveAllListeners();
            set.image.color = Color.white;
            set.actUpdateColor = null;

            return set;
        }
    }
#endif
}
