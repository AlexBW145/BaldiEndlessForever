using EndlessFloorsForever.Components;
using HarmonyLib;
using MTM101BaldAPI;
using MTM101BaldAPI.OptionsAPI;
using MTM101BaldAPI.PlusExtensions;
using MTM101BaldAPI.Reflection;
using MTM101BaldAPI.Registers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using TMPro;
using UnityEngine;

namespace EndlessFloorsForever.Patches
{
    [HarmonyPatch]
    class GamePatches
    {
        // Made a game manager for the math, useless...
        /*[HarmonyPatch(typeof(BaseGameManager), nameof(BaseGameManager.CollectNotebooks)), HarmonyPostfix]
        static void TweakBaldiAnger(BaseGameManager __instance, int count, float ___notebookAngerVal)
        {
            int standardCount = (EndlessForeverPlugin.currentFloorData.myFloorBaldi == 1) ? 4 : (EndlessForeverPlugin.currentFloorData.myFloorBaldi == 2) ? 7 : 9;
            if (__instance.NotebookTotal > standardCount)
            {
                __instance.AngerBaldi(-(((float)count) * ___notebookAngerVal));
                float angerAdditive = 0f;
                float stretchedTotal = ((float)standardCount + angerAdditive) / (float)__instance.NotebookTotal;
                __instance.AngerBaldi((((float)count) * ___notebookAngerVal) * stretchedTotal);
            }
        }*/

        [HarmonyPatch(typeof(NoLateTeacher), nameof(NoLateTeacher.PlayerCaught)), HarmonyPrefix]
        static void PompIncreasedTime(NoLateTeacher __instance, ref float ___classTime, ref int ___successPoints)
        {
            if (CoreGameManager.Instance.sceneObject != EndlessForeverPlugin.Instance.inflevel) return;
            float timeIncrease = Mathf.Floor((EndlessForeverPlugin.currentFloorData.classRoomCount * 5f) / 60f) * 60f;
            ___classTime = Mathf.Min(120f + timeIncrease, 540f);
        }

        [HarmonyPatch(typeof(TimeOut), nameof(TimeOut.Begin)), HarmonyPostfix]
        static void Time99th()
        {
            if (CoreGameManager.Instance.sceneObject == EndlessForeverPlugin.Instance.inflevel && BaseGameManager.Instance is InfGameManager && ((InfGameManager)BaseGameManager.Instance).Is99)
                MusicManager.Instance.PlayMidi(EndlessForeverPlugin.arcadeAssets.Get<string>("F99Finale"), true);
        }
    }

    /*[HarmonyPatch(typeof(StoreRoomFunction))]
    class ShopPatches
    {
        static MethodInfo Close = AccessTools.Method(typeof(StoreRoomFunction), "Close");
        static MethodInfo Open = AccessTools.Method(typeof(StoreRoomFunction), "Open");
        [HarmonyPatch(nameof(StoreRoomFunction.OnGenerationFinished)), HarmonyPostfix]
        static void CloseStoreIfPossible(StoreRoomFunction __instance)
        {
            if (EndlessForeverPlugin.Instance.InGameMode && __instance.Room.ec.notebookTotal > 4)
                Close.Invoke(__instance, []);
        }
        [HarmonyPatch("Update"), HarmonyPrefix]
        static void OpenStoreByThat(StoreRoomFunction __instance, ref int ___notebooksAtLastReset, ref int ___notebooksPerReset, ref bool ___open)
        {
            if (EndlessForeverPlugin.Instance.InGameMode && !___open && BaseGameManager.Instance.FoundNotebooks - ___notebooksAtLastReset >= ___notebooksPerReset)
                Open.Invoke(__instance, []);
        }
    }*/

    [HarmonyPatch(typeof(Pickup))]
    class PickupPatches
    {
        [HarmonyPatch(typeof(Pickup), nameof(Pickup.AssignItem)), HarmonyPrefix]
        internal static bool PickupPatch(Pickup __instance, ItemObject item, ref bool ___stillHasItem)
        {
            if (item.itemType.ToStringExtended<Items>() == "EndlessBounty")
            {
                ___stillHasItem = true;
                __instance.item = item;
                ItemObject thechosenitem = CoreGameManager.Instance.NoneItem;
                if (CoreGameManager.Instance.sceneObject?.levelTitle == "PIT")
                    thechosenitem = WeightedItemObject.RandomSelection(CoreGameManager.Instance.nextLevel.GetCurrentCustomLevelObject().potentialItems.Where(item => item.selection.addToInventory && item.selection.price != 0 && item.selection.price < int.MaxValue).ToArray());
                else if (CoreGameManager.Instance.sceneObject?.extraAsset != null)
                    thechosenitem = WeightedItemObject.RandomSelection(CoreGameManager.Instance.sceneObject?.extraAsset?.potentialItems.Where(item => item.selection.addToInventory && item.selection.price != 0 && item.selection.price < int.MaxValue).ToArray());
                else if (BaseGameManager.Instance.levelObject != null)
                    thechosenitem = WeightedItemObject.RandomSelection(BaseGameManager.Instance.levelObject?.potentialItems.Where(item => item.selection.addToInventory && item.selection.price != 0 && item.selection.price < int.MaxValue).ToArray());
                __instance.gameObject.GetComponent<BountyPickup>().item = thechosenitem;
                __instance.transform.name = "Item_Bounty" + thechosenitem.name;
                
                __instance.showDescription = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Pickup), "Start"), HarmonyPostfix]
        static void PickupStartHack(Pickup __instance, ref bool ___stillHasItem) => PickupPatch(__instance, __instance.item, ref ___stillHasItem);

        [HarmonyPatch(typeof(Pickup), nameof(Pickup.Collect)), HarmonyPrefix]
        static bool PickupCollectPatch(Pickup __instance, int player, ref bool ___stillHasItem, ref Pickup.PickupInteractionDelegate ___OnItemCollected)
        {
            if (__instance.GetComponent<BountyPickup>() != null)
            {
                GameObject.Destroy(__instance.GetComponent<BountyPickup>());
                __instance.AssignItem(CoreGameManager.Instance.NoneItem);
                ___stillHasItem = false;
                __instance.gameObject.SetActive(false);
                if (__instance.icon != null)
                    __instance.icon.spriteRenderer.enabled = false;
                CoreGameManager.Instance.audMan.PlaySingle(__instance.sound);
                CoreGameManager.Instance.GetHud(player).CloseTooltip();
                ___OnItemCollected?.Invoke(__instance, player);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Pickup), nameof(Pickup.Clicked)), HarmonyPrefix]
        static bool PickupClickedPatch(Pickup __instance, int player, ref Pickup.PickupInteractionDelegate ___OnItemDenied, ref Pickup.PickupInteractionDelegate ___OnItemPurchased)
        {
            if (__instance.GetComponent<BountyPickup>() != null)
            {
                var bounty = __instance.GetComponent<BountyPickup>();
                if ((CoreGameManager.Instance.GetPlayer(player).itm.Has(bounty.item.itemType) && !__instance.free) || __instance.free)
                {
                    CoreGameManager.Instance.AddPoints(bounty.value, player, true, false, false);
                    ___OnItemPurchased.Invoke(__instance, player);
                    __instance.Collect(player);
                    if (!__instance.free)
                        CoreGameManager.Instance.GetPlayer(player).itm.Remove(bounty.item.itemType);
                    return false;
                }
                ___OnItemDenied?.Invoke(__instance, player);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(ElevatorScreen))]
    class ElevatorPatches
    {
        [HarmonyPatch("Start"), HarmonyPrefix]
        static void ElevatorScreenAddLives(ref Sprite[] ___lifeImages)
        {
            if (___lifeImages.Length > 4) return;
            ___lifeImages = ___lifeImages.AddRangeToArray([EndlessForeverPlugin.arcadeAssets.Get<Sprite>("LifeTubes4"), EndlessForeverPlugin.arcadeAssets.Get<Sprite>("LifeTubes5"), EndlessForeverPlugin.arcadeAssets.Get<Sprite>("LifeTubes6")]);
        }
        [HarmonyPatch(nameof(ElevatorScreen.Initialize)), HarmonyPostfix]
        static void MultiplierNonZero(ref int ___ytpMultiplier)
        {
            Mathf.Clamp(___ytpMultiplier, 1, ___ytpMultiplier);
        }
        [HarmonyPatch(nameof(ElevatorScreen.UpdateFloorDisplay)), HarmonyPostfix]
        static void ItNeedaFit(ref TMP_Text ___floorText)
        {
            if (___floorText.text.Length > 3)
                ___floorText.autoSizeTextContainer = true;
        }
    }
}
