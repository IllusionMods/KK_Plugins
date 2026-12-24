using ChaCustom;
using HarmonyLib;
using System;
using System.Globalization;
using TMPro;
using UniRx;
using UnityEngine.UI;

namespace KK_Plugins
{
    public partial class Pushup
    {
        public class SliderManager
        {
            private bool DoEvents = true;

            internal SliderManager(PushupController pushUpController) => InitSliders(pushUpController);

            public void ReinitSliders(PushupController pushUpController)
            {
                DoEvents = false;
                InitSliders(pushUpController);
                DoEvents = true;
            }

            private void InitSliders(PushupController pushUpController)
            {
                InitSliders(pushUpController, CustomBase.Instance.gameObject.GetComponentInChildren<CvsBreast>(true));
                //The slider list tab has its own copies of the chest sliders, with the same field names
                InitSliders(pushUpController, CustomBase.Instance.gameObject.GetComponentInChildren<CvsBodyShapeAll>(true));
            }

            private void InitSliders(PushupController pushUpController, object sliderTab)
            {
                SetupSlider(pushUpController.BaseData.Size, f => pushUpController.BaseData.Size = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexSize] = f, "BustSize", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.VerticalPosition, f => pushUpController.BaseData.VerticalPosition = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexVerticalPosition] = f, "BustY", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.HorizontalAngle, f => pushUpController.BaseData.HorizontalAngle = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexHorizontalAngle] = f, "BustRotX", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.HorizontalPosition, f => pushUpController.BaseData.HorizontalPosition = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexHorizontalPosition] = f, "BustX", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.VerticalAngle, f => pushUpController.BaseData.VerticalAngle = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexVerticalAngle] = f, "BustRotY", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.Depth, f => pushUpController.BaseData.Depth = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexDepth] = f, "BustSharp", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.Roundness, f => pushUpController.BaseData.Roundness = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexRoundness] = f, "BustForm", pushUpController, sliderTab);

                SetupSlider(pushUpController.BaseData.Softness, f => pushUpController.BaseData.Softness = f, f => pushUpController.ChaControl.fileBody.bustSoftness = f, "BustSoftness", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.Weight, f => pushUpController.BaseData.Weight = f, f => pushUpController.ChaControl.fileBody.bustWeight = f, "BustWeight", pushUpController, sliderTab);

                SetupSlider(pushUpController.BaseData.AreolaDepth, f => pushUpController.BaseData.AreolaDepth = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexAreolaDepth] = f, "AreolaBulge", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.NippleWidth, f => pushUpController.BaseData.NippleWidth = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexNippleWidth] = f, "NipWeight", pushUpController, sliderTab);
                SetupSlider(pushUpController.BaseData.NippleDepth, f => pushUpController.BaseData.NippleDepth = f, f => pushUpController.ChaControl.fileBody.shapeValueBody[PushupConstants.IndexNippleDepth] = f, "NipStand", pushUpController, sliderTab);
            }

            private void SetupSlider(float baseValue, Action<float> sliderSetter, Action<float> bodySetter, string fieldname, PushupController pushupController, object sliderTab)
            {
                //Find the sliders for the chest area
                var slider = (Slider)Traverse.Create(sliderTab).Field($"sld{fieldname}").GetValue();
                var input = (TMP_InputField)Traverse.Create(sliderTab).Field($"inp{fieldname}").GetValue();

                bodySetter(baseValue);

                slider.value = baseValue;
                input.text = CustomBase.ConvertTextFromRate(0, 100, baseValue);

                if (!DoEvents) return;
                slider.onValueChanged.AsObservable().Subscribe(value =>
                {
                    if (!DoEvents) return;

                    //When user is updating the chest sliders set the BaseData
                    sliderSetter(value);
                    input.text = Math.Round(value * 100).ToString(CultureInfo.InvariantCulture);
                    //Wait for the event handlers of the game to finish, in the slider list tab they set the body to the slider value
                    pushupController.RecalculateBody(coroutine: true);
                });
            }
        }
    }
}
