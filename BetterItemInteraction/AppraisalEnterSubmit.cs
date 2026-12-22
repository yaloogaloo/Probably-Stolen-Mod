using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BetterItemInteraction
{
    [HarmonyPatch(typeof(InspectionUIManager))]
    internal static class AppraisalEnterSubmit
    {
        static InspectionUIManager boundManager;
        static TMP_InputField boundInput;
        static Button boundSubmitButton;
        static bool pendingEnterSubmit;
        static int pendingFrame;
        static bool isSubmitting;

        [HarmonyPostfix]
        [HarmonyPatch("Start")]
        static void OnStart(InspectionUIManager __instance) => Bind(__instance);

        [HarmonyPostfix]
        [HarmonyPatch(nameof(InspectionUIManager.CloseUI))]
        static void OnCloseUI(InspectionUIManager __instance)
        {
            if (__instance == boundManager) pendingEnterSubmit = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(InspectionUIManager.ResetUI))]
        static void OnResetUI(InspectionUIManager __instance)
        {
            if (__instance == boundManager) pendingEnterSubmit = false;
        }

        static void Bind(InspectionUIManager manager)
        {
            if (manager == null || manager.apprisalServiceInputField == null) return;
            var input = manager.apprisalServiceInputField;
            if (boundManager == manager && boundInput == input) return;

            if (boundInput != null)
            {
                boundInput.onSubmit.RemoveListener(OnInputSubmit);
                boundInput.onEndEdit.RemoveListener(OnInputEndEdit);
            }

            boundManager = manager;
            boundInput = input;
            boundSubmitButton = FindSubmitButton(manager);
            pendingEnterSubmit = false;
            input.onSubmit.AddListener(OnInputSubmit);
            input.onEndEdit.AddListener(OnInputEndEdit);
        }

        static void OnInputSubmit(string _)
        {
            pendingEnterSubmit = false;
            if (isSubmitting || boundManager == null || boundInput == null) return;
            if (!boundInput.isFocused || !IsEnterKey() || !IsAppraisalActive(boundManager)) return;
            pendingEnterSubmit = true;
            pendingFrame = Time.frameCount;
        }

        static void OnInputEndEdit(string _)
        {
            if (!pendingEnterSubmit) return;
            bool sameFrame = pendingFrame == Time.frameCount;
            pendingEnterSubmit = false;
            if (!sameFrame || isSubmitting || boundManager == null || boundInput == null) return;
            if (!IsAppraisalActive(boundManager)) return;

            if (boundManager.isEditingAppraisalField)
                boundManager.FinishEditingAppraisalField();

            if (!IsAppraisalActive(boundManager)) return;
            if (boundSubmitButton == null) boundSubmitButton = FindSubmitButton(boundManager);
            if (boundSubmitButton == null || !boundSubmitButton.gameObject.activeInHierarchy ||
                !boundSubmitButton.IsActive() || !boundSubmitButton.IsInteractable())
                return;

            isSubmitting = true;
            try { boundSubmitButton.onClick.Invoke(); }
            finally { isSubmitting = false; }

            if (EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject == boundInput.gameObject &&
                (boundManager.panel == null || !boundManager.panel.activeInHierarchy))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        static bool IsEnterKey() =>
            Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
            Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);

        static bool IsAppraisalActive(InspectionUIManager manager) =>
            manager.panel != null && manager.panel.activeInHierarchy &&
            manager.appraisalPanel != null && manager.appraisalPanel.activeInHierarchy &&
            manager.currentInspectingItem != null;

        static Button FindSubmitButton(InspectionUIManager manager)
        {
            if (manager == null || manager.appraisalPanel == null) return null;
            var buttons = manager.appraisalPanel.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null || button.onClick == null) continue;
                int count = button.onClick.GetPersistentEventCount();
                for (int j = 0; j < count; j++)
                {
                    if (button.onClick.GetPersistentTarget(j) == manager &&
                        button.onClick.GetPersistentMethodName(j) == nameof(InspectionUIManager.OnAppraisalServiceEstimated))
                        return button;
                }
            }
            return null;
        }
    }
}
