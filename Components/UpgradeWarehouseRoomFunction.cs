using HarmonyLib;
using MTM101BaldAPI;
using MTM101BaldAPI.Components.Animation;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace EndlessFloorsForever.Components
{
    public class UpgradeWarehouseRoomFunction : RoomFunction
    {
        [SerializeField]
        internal Transform roomBase;
        
        [SerializeField]
        internal PriceTag[] tags = new PriceTag[0];
        private List<Pickup> pickups = new List<Pickup>();
        private float minSaleDiscount = 0.5f, maxSaleDiscount = 0.9f;

        [SerializeField]
        private int alarmNoiseValue = 127, restockPrice = 250, aidLimit = 100;

        [SerializeField]
        private float saleChance = 0.05f, baldiStealAnger = 2.5f;

        private int notebooksAtLastReset, totalCustomers;

        private bool playerEntered, playerLeft, itemPurchased, inGameMode, open, thief, alarmStarted;

        [SerializeField]
        internal SoundObject audBell, audAlarm;
        [SerializeField]
        internal AudioManager alarmAudioManager;
        [SerializeField]
        internal TextMeshPro mapPriceText;

        [SerializeField]
        internal CustomSpriteRendererAnimator animator;
        [SerializeField]
        internal CustomVolumeAnimator mouthAnimator;
        [SerializeField]
        internal AudioManager storekeeperAudMan;
        [SerializeField]
        internal Transform johnnyHotspot;
        [SerializeField] internal ItemObject stickerBase;

        [SerializeField] internal SoundObject audWelcome, audFirstTime, audBuy1, audBuy2, audAid, audDenied1, audDenied2, audDenied3, audExit1, audExit2, audBuyExit1, audBuyExit2, audBusPass, audFieldTrip, audMap;

        internal static readonly List<string[]> animDefines = new List<string[]>();

        public override void Initialize(RoomController room)
        {
            base.Initialize(room);
            johnnyHotspot.GetComponent<ItemAcceptor>().OnInsert = new UnityEvent();
            johnnyHotspot.GetComponent<ItemAcceptor>().OnInsert.AddListener(GivenBusPass);
            mouthAnimator.animations = animDefines[0];
            roomBase.SetParent(room.objectObject.transform);
            inGameMode = CoreGameManager.Instance.sceneObject.levelTitle == "PIT";

            for (int i = 0; i < Mathf.FloorToInt(Mathf.Abs(BaseGameManager.Instance.CurrentLevel) / 4) + 2 && i < room.itemSpawnPoints.Count; i++)
            {
                ItemSpawnPoint itemSpawnPoint = room.itemSpawnPoints[i];
                Pickup pickup = room.ec.CreateItem(room, CoreGameManager.Instance.NoneItem, itemSpawnPoint.position);
                pickup.OnItemPurchased += ItemPurchased;
                pickup.OnItemDenied += ItemDenied;
                pickup.OnItemCollected += ItemCollected;
                pickup.showDescription = true;
                pickups.Add(pickup);
            }

            Restock();

            room.itemSpawnPoints.Clear();
            var button = roomBase.gameObject.GetComponentsInChildren<GameButton>()[0];
            var uevent = new UnityEvent();
            uevent.AddListener(PurchaseRestock);
            AccessTools.DeclaredField(typeof(GameButton), "OnPress").SetValue(button.GetComponent<GameButton>(), uevent);
            button = roomBase.gameObject.GetComponentsInChildren<GameButton>()[1];
            var uevent2 = new UnityEvent();
            uevent2.AddListener(PurchaseMap);
            AccessTools.DeclaredField(typeof(GameButton), "OnPress").SetValue(button.GetComponent<GameButton>(), uevent2);
        }

        void Update()
        {
            if (room.ec.timeOut && totalCustomers <= 0 && open)
                Close();

            if (storekeeperAudMan.QueuedAudioIsPlaying)
            {
                if (new AudioClip[] { audExit1.soundClip, audExit2.soundClip, audDenied1.soundClip, audDenied3.soundClip }.Contains(storekeeperAudMan.audioDevice.clip))
                    mouthAnimator.animations = animDefines[2];
                else if (storekeeperAudMan.audioDevice.clip == audDenied2.soundClip)
                    mouthAnimator.animations = animDefines[1];
                else if (new AudioClip[] { audMap.soundClip, audAid.soundClip, audExit2.soundClip, audBusPass.soundClip }.Contains(storekeeperAudMan.audioDevice.clip))
                    mouthAnimator.animations = animDefines[3];
                else
                    mouthAnimator.animations = animDefines[0];
            }
        }

        private void Restock()
        {
            for (int i = 0; i < pickups.Count; i++)
            {
                if (BaseGameManager.Instance.GameMode != GameMode.Endless)
                {
                    pickups[i].AssignItem(stickerBase);
                    pickups[i].price = pickups[i].item.price;
                    UpdateTag(pickups[i], tags[i]);
                    pickups[i].gameObject.SetActive(true);
                    pickups[i].showDescription = true;
                }
                else
                {
                    pickups[i].gameObject.SetActive(false);
                }
            }
        }
        [Obsolete("v0.13.X version is in use, DO NOT USE THIS!", true)]
        public void PopulateShop()
        {
            MTM101BaldiDevAPI.CauseCrash(EndlessForeverPlugin.Instance.Info, new NotImplementedException("Attempted to call `PopulateShop()` in v0.13.X"));
        }
        [Obsolete("v0.13.X version is in use, DO NOT USE THIS!", true)]
        public static StandardUpgrade GetRandomValidUpgrade(int seed)
        {
            List<WeightedSelection<StandardUpgrade>> upgradesTemp = new List<WeightedSelection<StandardUpgrade>>();
            EndlessForeverPlugin.Upgrades.Do(x =>
            {
                if (x.Key == "none") return;
                if (x.Value.weight == 0) return;
                if (!x.Value.ShouldAppear(EndlessForeverPlugin.Instance.gameSave.GetUpgradeCount(x.Value.id))) return;
                upgradesTemp.Add(new WeightedSelection<StandardUpgrade>()
                {
                    selection = x.Value,
                    weight = x.Value.weight
                });
            });
            WeightedSelection<StandardUpgrade>[] weightedUpgrades = upgradesTemp.ToArray();
            if (weightedUpgrades.Length == 0) return null;
            return WeightedSelection<StandardUpgrade>.ControlledRandomSelection(weightedUpgrades, new System.Random(seed));
        }

        public void UpdateTag(Pickup pickup, PriceTag tag)
        {
            if (pickup.item.itemType == Items.None)
            {
                pickup.gameObject.SetActive(false);
                tag.SetText(LocalizationManager.Instance.GetLocalizedText("TAG_Sold"));
                return;
            }
            int originalPrice = pickup.item.price, finalPrice = originalPrice;
            if (UnityEngine.Random.value < saleChance)
            {
                float discount = UnityEngine.Random.Range(minSaleDiscount, maxSaleDiscount); // Hi there are stickers.
                float discount2 = finalPrice * discount;
                finalPrice = Mathf.RoundToInt(discount2 - discount2 % 10f);
                tag.SetSale(originalPrice, finalPrice);
            }
            else
                tag.SetText(finalPrice.ToString());
            pickup.price = finalPrice;
            pickup.free = false;
            pickup.gameObject.SetActive(true);
        }
        
        public override void OnGenerationFinished()
        {
            base.OnGenerationFinished();
            mouthAnimator.audioSource = storekeeperAudMan.audioDevice;
            if (inGameMode && !EndlessForeverPlugin.Instance.gameSave.IsInfGamemode)
                Close();
            else
                Open();
            if (inGameMode)
            {
                foreach (var door in room.GetPotentialDoorCells().FindAll(door => door.Tile.gameObject.GetComponentInChildren<Door>() != null))
                {
                    Door dor = door.Tile.gameObject.GetComponentInChildren<Door>();
                    dor.aTile.SetShape(0, TileShapeMask.Open);
                    dor.bTile.SetShape(0, TileShapeMask.Open);
                }
                mapPriceText.text = CoreGameManager.Instance.nextLevel.mapPrice.ToString();
            }
            else
            {
                mapPriceText.text = "";
                roomBase.gameObject.GetComponentsInChildren<GameButton>()[1].gameObject.SetActive(false);
            }
        }

        public override void OnPlayerEnter(PlayerManager player)
        {
            base.OnPlayerEnter(player);
            totalCustomers++;
            CoreGameManager.Instance.GetHud(player.playerNumber).PointsAnimator.ShowDisplay(val: true);
            if (open)
            {
                if (!playerEntered)
                {
                    playerEntered = true;
                    storekeeperAudMan.QueueAudio(audWelcome);
                    if (inGameMode && !EndlessForeverPlugin.Instance.firstEncounters.Item2)
                    {
                        storekeeperAudMan.QueueAudio(audFirstTime);
                        EndlessForeverPlugin.Instance.firstEncounters = new Tuple<bool, bool, bool>(EndlessForeverPlugin.Instance.firstEncounters.Item1, true, EndlessForeverPlugin.Instance.firstEncounters.Item3);
                    }
                }

                johnnyHotspot.gameObject.SetActive(!CoreGameManager.Instance.tripPlayed && CoreGameManager.Instance.tripAvailable && inGameMode);
            }
            else
            {
                foreach (Door door in room.doors)
                    door.Unlock();
            }
        }

        public override void OnNpcEnter(NPC npc)
        {
            base.OnNpcEnter(npc);
            totalCustomers++;
            if (open)
            {
                return;
            }

            foreach (Door door in room.doors)
            {
                door.Unlock();
            }
        }

        public override void OnPlayerStay(PlayerManager player)
        {
            base.OnPlayerStay(player);
            if (!open)
            {
                player.RuleBreak("Faculty", 1f, 0.25f);
            }
        }

        public override void OnPlayerExit(PlayerManager player)
        {
            base.OnPlayerExit(player);
            totalCustomers--;
            CoreGameManager.Instance.GetHud(player.playerNumber).PointsAnimator.ShowDisplay(val: false);
            if (open)
            {
                if (!playerLeft)
                {
                    playerLeft = true;
                    if (itemPurchased)
                        storekeeperAudMan.QueueRandomAudio([audBuyExit1, audBuyExit2]);
                    else
                        storekeeperAudMan.QueueRandomAudio([audExit1, audExit2]);
                }

                return;
            }

            player.RuleBreak("Faculty", 1f);
            if (totalCustomers > 0)
                return;

            totalCustomers = 0;
            foreach (Door door in room.doors)
            {
                door.Lock(true);
            }
        }

        public override void OnNpcExit(NPC npc)
        {
            base.OnNpcExit(npc);
            totalCustomers--;
            if (open || totalCustomers > 0)
            {
                return;
            }

            totalCustomers = 0;
            foreach (Door door in room.doors)
            {
                door.Lock(cancelTimer: true);
            }
        }

        private void ItemPurchased(Pickup pickup, int player)
        {
            if (open)
            {
                itemPurchased = true;
                playerLeft = false;
                
                if (!storekeeperAudMan.QueuedUp)
                    storekeeperAudMan.QueueRandomAudio([audBuy1, audBuy2]);
            }
        }

        private void ItemCollected(Pickup pickup, int player)
        {
            MarkItemAsSold(pickup);
            pickup.price = 0;
            pickup.showDescription = false;

            if (!open)
            {
                thief = true;
                BaseGameManager.Instance.AngerBaldi(baldiStealAnger);
                if (!alarmStarted)
                    SetOffAlarm();
            }
        }

        private void ItemDenied(Pickup pickup, int player)
        {
            if (open)
            {
                if (pickup != null && !EndlessForeverPlugin.Instance.gameSave.upgradeStoreHelped && pickup.price - CoreGameManager.Instance.GetPoints(player) <= aidLimit)
                {
                    pickup.Collect(player);
                    storekeeperAudMan.FlushQueue(true);
                    storekeeperAudMan.QueueAudio(audAid);
                    EndlessForeverPlugin.Instance.gameSave.upgradeStoreHelped = true;
                    CoreGameManager.Instance.AddPoints(-CoreGameManager.Instance.GetPoints(player), player, true, false, false);
                    itemPurchased = true;
                    playerLeft = false;
                }
                else if (!storekeeperAudMan.QueuedUp)
                    storekeeperAudMan.QueueRandomAudio([audDenied1, audDenied2, audDenied3]);
            }
        }

        internal void PurchaseRestock()
        {
            if (!open) return;
            if (CoreGameManager.Instance.GetPoints(0) >= restockPrice)
            {
                Restock();
                CoreGameManager.Instance.AddPoints(-restockPrice, 0, true, false, false);
                CoreGameManager.Instance.audMan.PlaySingle(audBell);
                if (!storekeeperAudMan.QueuedUp)
                    storekeeperAudMan.QueueRandomAudio([audBuy1, audBuy2]);

                itemPurchased = true;
                playerLeft = false;
            }
            else
            {
                ItemDenied(null, 0);
            }
        }

        internal void PurchaseMap()
        {
            if (CoreGameManager.Instance.levelMapHasBeenPurchasedFor == CoreGameManager.Instance.nextLevel || CoreGameManager.Instance.saveMapPurchased || !inGameMode || !open) return;
            bool purchased = false;
            if (CoreGameManager.Instance.GetPoints(0) >= CoreGameManager.Instance.nextLevel.mapPrice)
            {
                purchased = true;
                CoreGameManager.Instance.AddPoints(-CoreGameManager.Instance.nextLevel.mapPrice, 0, true, false, false);
                if (!storekeeperAudMan.QueuedUp)
                    storekeeperAudMan.QueueAudio(audMap);
            }
            else if (!CoreGameManager.Instance.johnnyHelped && CoreGameManager.Instance.nextLevel.mapPrice >= 1000 && CoreGameManager.Instance.nextLevel.mapPrice - CoreGameManager.Instance.GetPoints(0) <= 100)
            {
                CoreGameManager.Instance.johnnyHelped = true;
                purchased = true;
                CoreGameManager.Instance.AddPoints(-CoreGameManager.Instance.GetPoints(0), 0, true, false, false);
                storekeeperAudMan.FlushQueue(true);
                storekeeperAudMan.QueueAudio(audAid);
            }

            if (purchased)
            {
                CoreGameManager.Instance.levelMapHasBeenPurchasedFor = CoreGameManager.Instance.nextLevel;
                CoreGameManager.Instance.saveMapPurchased = true;
                
                CoreGameManager.Instance.audMan.PlaySingle(audBell);
                itemPurchased = true;
                playerLeft = false;
            }
            else
                ItemDenied(null, 0);
        }

        internal void GivenBusPass()
        {
            storekeeperAudMan.FlushQueue(true);
            storekeeperAudMan.QueueAudio(audBusPass);
            StartCoroutine(BusPassSequencer());
            itemPurchased = true;
            johnnyHotspot.gameObject.SetActive(value: false);
        }

        private IEnumerator BusPassSequencer()
        {
            yield return null;
            while (storekeeperAudMan.QueuedAudioIsPlaying)
                yield return null;

            BaseGameManager.Instance.CallSpecialManagerFunction(3, gameObject);
            storekeeperAudMan.QueueAudio(audFieldTrip);
        }

        private void MarkItemAsSold(Pickup pickup)
        {
            if (!open)
                return;

            if (pickup.price > 0)
                CoreGameManager.Instance.audMan.PlaySingle(audBell);

            for (int i = 0; i < pickups.Count; i++)
                if (pickups[i] == pickup)
                    tags[i].SetText(LocalizationManager.Instance.GetLocalizedText("TAG_Sold"));
        }

        private void SetOffAlarm()
        {
            alarmStarted = true;
            room.ec.MakeNoise(room.ec.RealRoomMid(room), alarmNoiseValue);
            alarmAudioManager.QueueAudio(audAlarm);
            alarmAudioManager.SetLoop(true);
            foreach (Cell cell in room.cells)
            {
                if (cell.hasLight)
                {
                    cell.lightColor = Color.red;
                    cell.SetLight(on: true);
                }
            }
        }

        private void Open()
        {
            open = true;
            animator.transform.parent.gameObject.SetActive(true);
            foreach (Door door in room.doors)
                door.Unlock();

            foreach (Cell cell in room.cells)
                if (cell.hasLight)
                    cell.SetLight(on: true);
        }

        private void Close()
        {
            open = false;
            animator.transform.parent.gameObject.SetActive(false);
            foreach (Door door in room.doors)
                door.Lock(true);

            foreach (Cell cell in room.cells)
                if (cell.hasLight)
                    cell.SetLight(on: false);

            foreach (Pickup pickup in pickups)
            {
                pickup.AssignItem(CoreGameManager.Instance.NoneItem);
                pickup.free = true;
                pickup.gameObject.SetActive(false);
            }
            for (int i = 0; i < tags.Count(); i++)
                tags[i].SetText(LocalizationManager.Instance.GetLocalizedText("TAG_Out"));
            if (inGameMode)
                foreach (var door in room.GetPotentialDoorCells().FindAll(door => door.Tile.gameObject.GetComponentInChildren<Door>() != null))
                    door.Tile.gameObject.GetComponentInChildren<Door>().Lock(true);
        }
    }
    [Obsolete("v0.13.X version is in use, DO NOT USE THIS!", true)]
    public class UpgradePickupMarker : MonoBehaviour
    {
        public StandardUpgrade upgrade;
        internal bool discounted;
        internal float discountRange;

        public static void UpdateAllUpgrades()
        {
            UpgradePickupMarker[] markers = GameObject.FindObjectsOfType<UpgradePickupMarker>();
            for (int i = 0; i < markers.Length; i++)
            {
                Pickup pickup = markers[i].gameObject.GetComponent<Pickup>();
                pickup.AssignItem(pickup.item); //refresh
            }
            /*if (BaseGameManager.Instance.Ec.rooms.Exists(store => store.functionObject.GetComponent<UpgradeWarehouseRoomFunction>() != null))
                BaseGameManager.Instance.Ec.rooms.Find(store => store.functionObject.GetComponent<UpgradeWarehouseRoomFunction>() != null).functionObject.GetComponent<UpgradeWarehouseRoomFunction>().UpdateAllTags();*/
        }
    }
}
