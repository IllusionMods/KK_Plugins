using MaterialEditorAPI;
using System;
using UnityEngine;
#if PH
using Studio;
#endif

namespace KK_Plugins.MaterialEditor
{
#if PH
    internal class StudioColorPalette : IMaterialEditorColorPalette
    {
        private int _slot = -1;
        private string _materialName;
        private UI_ColorInfo.UpdateColor _onChanged = null;

        private Studio.Studio Studio => Singleton<Studio.Studio>.Instance;

        public void Close()
        {
            var studio = Studio;
            try
            {
                if (studio != null)
                {
                    if (studio.colorPaletteCtrl != null)
                        studio.colorPaletteCtrl.visible = false;
                    if (studio.colorMenu != null && studio.colorMenu.winTitle != null)
                        studio.colorMenu.winTitle.text = "Color"; //Set as default name.
                }
            }
            finally
            {
                try
                {
                    if (studio != null && studio.colorMenu != null)
                        studio.colorMenu.updateColorFunc = null;
                }
                finally
                {
                    _onChanged = null;
                    _slot = -1;
                    _materialName = null;
                }
            }
        }

        public bool IsShowing(string title, object data, string materialName)
        {
            var studio = Studio;
            if (studio == null || studio.colorMenu == null || studio.colorMenu.winTitle == null || studio.colorPaletteCtrl == null)
                return false;

            return
                   studio.colorMenu.winTitle.text == title
                   && studio.colorPaletteCtrl.visible == true
                   && _slot == DataToSlot(data)
                   && _materialName == materialName;
        }

        public void SetColor(Color value)
        {
            var studio = Studio;
            if (studio == null || studio.colorMenu == null || studio.colorPaletteCtrl == null)
                return;

            studio.colorMenu.SetColor(value, UI_ColorInfo.ControlType.PresetsSample);
        }

        public void Setup(string title, object data, string materialName, Color color, Action<Color> onChanged, bool useAlpha)
        {
            var studio = Studio;
            if (studio == null || studio.colorMenu == null || studio.colorPaletteCtrl == null)
                return;

            if (studio.colorMenu.updateColorFunc == _onChanged)
                studio.colorPaletteCtrl.visible = !studio.colorPaletteCtrl.visible;
            else
                studio.colorPaletteCtrl.visible = true;
            if (studio.colorPaletteCtrl.visible)
            {
                studio.colorMenu.winTitle.text = title;
                studio.colorMenu.updateColorFunc = _onChanged;
                studio.colorMenu.updateColorFunc = new UI_ColorInfo.UpdateColor(onChanged);
                studio.colorMenu.SetColor(color, UI_ColorInfo.ControlType.PresetsSample);
            }
            _slot = DataToSlot(data);
            _materialName = materialName;
        }

        private static int DataToSlot(object data)
        {
            if (data is ObjectData objectData) //Character
                return objectData.Slot;
            else //Item
                return (int)data;
        }
    }
#else
    internal class StudioColorPalette : IMaterialEditorColorPalette
    {
        private int _slot = -1;
        private string _materialName;
        private string _title;
        private Action<Color> _onChanged;
        private bool _useAlpha;

        private Studio.Studio Studio => Singleton<Studio.Studio>.Instance;

        public void Close()
        {
            try
            {
                var studio = Studio;
                var palette = studio != null ? studio.colorPalette : null;
                if (palette != null)
                {
                    try
                    {
                        palette.Close();
                    }
                    finally
                    {
                        // Close() hides the CanvasGroup but leaves the reactive
                        // visible flag set. Reset it so a later Setup(...), which
                        // sets visible=true, emits the transition and reopens it.
                        palette.visible = false;
                    }
                }
            }
            finally
            {
                _slot = -1;
                _materialName = null;
                _title = null;
                _onChanged = null;
                _useAlpha = false;
            }
        }

        public bool IsShowing(string title, object data, string materialName)
        {
            var studio = Studio;
            var palette = studio != null ? studio.colorPalette : null;
            if (palette == null)
                return false;

            return palette.Check(title)
                   && _slot == DataToSlot(data)
                   && _materialName == materialName;
        }

        public void SetColor(Color value)
        {
            if (_title == null || _onChanged == null)
                return;

            var studio = Studio;
            var palette = studio != null ? studio.colorPalette : null;
            if (palette == null)
                return;

            palette.Setup(_title, value, _onChanged, _useAlpha);
        }

        public void Setup(string title, object data, string materialName, Color color, Action<Color> onChanged, bool useAlpha)
        {
            var studio = Studio;
            var palette = studio != null ? studio.colorPalette : null;
            if (palette == null)
                return;

            if (!palette.isOpen)
            {
                // The palette's native close button also leaves its reactive
                // visible flag set. Rearm it before asking Setup() to open.
                palette.visible = false;
            }
            palette.Setup(title, color, onChanged, useAlpha);

            _slot = DataToSlot(data);

            _materialName = materialName;
            _title = title;
            _onChanged = onChanged;
            _useAlpha = useAlpha;
        }

        private static int DataToSlot(object data)
        {
            if (data is ObjectData objectData) //Character
                return objectData.Slot;
            else //Item
                return (int)data;
        }
    }
#endif
}
