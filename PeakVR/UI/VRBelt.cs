using System.Linq;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.UI;
using Zorro.Core;

namespace PeakVR.UI;

/// <summary>
/// PEAK's three item slots, worn around the waist. Look down and they fade in, each with its item floating in it.
/// Reach in with either hand and squeeze the grip to take one out, and let go over the belt to put it back.
/// </summary>
public static class VRBelt
{
    // Metres and degrees.
    private const float BelowNeck = 0.43f;
    private const float Forward = 0.42f;
    private const float Spread = 27f;
    private const float FrameSize = 0.1f;
    private const float ItemSize = 0.078f;
    /// <summary>The item floats this far in front of its frame.</summary>
    private const float Float = 0.028f;
    private const float LowestAboveFloor = 0.2f;

    private const float TakeReach = 0.11f;
    private const float StoreReach = 0.14f;

    private static readonly Color HoverColor = new(1f, 0.8f, 0.1f, 0.45f);

    private const float ShowAngle = 29f;
    private const float HideAngle = 39f;
    /// <summary>Looking at the horizon never shows it, however low the headset sits.</summary>
    private const float LeastPitch = 18f;

    private const float FadeTime = 0.16f;
    private const float ShrinkTime = 0.28f;
    private const float GrowTime = 0.2f;

    /// <summary>One of PEAK's slots, and where on the belt it hangs.</summary>
    private sealed class Slot
    {
        public int Index, Place;
        public InventoryItemUI Frame;
        public Canvas Canvas;
        public CanvasGroup Group;
        /// <summary>PEAK pops a slot solid white when it's picked. This glows softly instead.</summary>
        public Image Glow;
        public Transform OldParent;
        public int OldIndex;
        public float Units;
        public Vector2 Size;

        public ItemModel Model;
        /// <summary>0 on the belt, 1 in the hand. In between, the item is on its way.</summary>
        public float InHand;
        /// <summary>Makes something that just arrived grow into its slot.</summary>
        public float Arrived;
        public float Hover;
        public Vector3 HandOffset;
        public Quaternion HandRotation = Quaternion.identity;

        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
    }

    private static readonly Slot[] Slots = new Slot[3];

    private static GUIManager owner;
    private static GUIManager refused;
    private static Vector3 backpackScale, spareScale;
    private static bool looking;
    private static float shown;
    /// <summary>The slot each hand could use right now, or -1.</summary>
    private static readonly int[] Hovered = { -1, -1 };
    private static Item hiddenItem;

    private static bool Attached => owner && Slots[0] != null;

    private static bool IsHovered(Slot slot) => Hovered[0] == slot.Index || Hovered[1] == slot.Index;

    public static void Tick(Character character)
    {
        GUIManager gui = GUIManager.instance;
        if ((!owner || owner != gui) && Slots[0] != null)
            Clear();

        bool wanted = gui && gui != refused && VRRig.InBody && character && character.player && VRCanvases.Layer >= 0;
        if (wanted && !Attached)
            Attach(gui);
        else if (!wanted && Attached)
            GiveBack();
        if (!Attached)
            return;

        Place();
        UpdateShown(character);
        FollowItems(character);
        UpdateHover(character);
        Place();
    }

    #region Taking and storing

    /// <summary>Takes the item under the hand out of its slot. Returns true if there was one.</summary>
    public static bool TryTake(Character character, int hand)
    {
        if (!Attached || Hovered[hand] < 0 || !CanSwitch(character) || !VRItems.CanTakeAnother(character, hand) || character.input.itemSwitchBlocked)
            return false;
        CharacterItems items = character.refs.items;
        items.lastSwitched = Time.time;
        items.EquipSlot(Optionable<byte>.Some((byte)Hovered[hand]));
        Haptics.Pulse(VRInput.Get(hand), 0.5f, 0.05f);
        return true;
    }

    /// <summary>Puts away the item in the hand if it's being let go of over the belt.</summary>
    public static bool TryStore(Character character, Item item)
    {
        if (!Attached || !CanSwitch(character))
            return false;
        VRController controller = VRInput.Get(VRItems.Hand);
        Slot over = Nearest(VRRig.HandPosition(VRItems.Hand), StoreReach, _ => true);
        if (over == null)
            return false;
        CharacterItems items = character.refs.items;
        Slot mine = HeldSlot(character);
        if (mine == null || !item.UIData.canPocket || character.data.currentStickyItem)
        {
            // Too big for a pocket, so it falls instead.
            Haptics.Pulse(controller, 0.8f, 0.12f);
            return false;
        }

        // Any empty place will do, so trade places with the one the player chose.
        if (IsEmpty(character, over))
            (mine.Place, over.Place) = (over.Place, mine.Place);
        items.lastSwitched = Time.time;
        items.EquipSlot(Optionable<byte>.None);
        Haptics.Pulse(controller, 0.4f, 0.05f);
        return true;
    }

    private static bool CanSwitch(Character character)
    {
        CharacterData data = character.data;
        return data.fullyConscious && !data.isClimbing && !data.isRopeClimbing && !data.isVineClimbing && !character.refs.items.lockedFromSwitching;
    }

    private static Slot HeldSlot(Character character)
    {
        Optionable<byte> selected = character.refs.items.currentSelectedSlot;
        return character.data.currentItem && selected.IsSome && selected.Value < Slots.Length ? Slots[selected.Value] : null;
    }

    private static ItemSlot Contents(Character character, Slot slot) =>
        slot.Index < character.player.itemSlots.Length ? character.player.itemSlots[slot.Index] : null;

    private static bool IsEmpty(Character character, Slot slot) => Contents(character, slot)?.IsEmpty() ?? true;

    private static Slot Nearest(Vector3 position, float reach, System.Func<Slot, bool> suits)
    {
        Slot best = null;
        float nearest = reach * VRRig.Scale;
        foreach (Slot slot in Slots)
        {
            float distance = (slot.Position - position).magnitude;
            if (distance >= nearest || !suits(slot))
                continue;
            nearest = distance;
            best = slot;
        }
        return best;
    }

    #endregion

    #region Every frame

    private static void UpdateShown(Character character)
    {
        Vector3 gaze = VRRig.ToWorld(VRInput.HeadRotation) * Vector3.forward;
        Vector3 middle = Vector3.zero;
        foreach (Slot slot in Slots)
            middle += slot.Position / Slots.Length;
        float angle = Vector3.Angle(gaze, middle - VRRig.Head);
        float pitch = Mathf.Asin(Mathf.Clamp(-gaze.y, -1f, 1f)) * Mathf.Rad2Deg;
        looking = angle < (looking ? HideAngle : ShowAngle) && pitch > LeastPitch;

        // Someone who knows where their belt is doesn't have to look at it to put something away.
        bool reaching = HeldSlot(character) != null && VRInput.Get(VRItems.Hand).Tracked && Nearest(VRRig.HandPosition(VRItems.Hand), TakeReach, _ => true) != null;
        bool visible = (looking || reaching) && CanSwitch(character) && !VRCanvases.MenuOpen && !VRCanvases.WheelOpen
                       && !VRBinoculars.Active && !VRScreenEffects.IsLoading && owner.hudCanvas.enabled;
        shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, Time.unscaledDeltaTime / FadeTime);
        foreach (Slot slot in Slots)
        {
            slot.Canvas.enabled = shown > 0.01f;
            slot.Group.alpha = shown;
            // The real item is in there, so it doesn't need its picture. PEAK keeps switching that back on, along with
            // the marks it puts on a selected slot.
            slot.Frame.icon.canvasRenderer.SetAlpha(0f);
            slot.Frame.fill.canvasRenderer.SetAlpha(0f);
            if (slot.Frame.selectedSlotIcon)
                slot.Frame.selectedSlotIcon.canvasRenderer.SetAlpha(0f);
            slot.Frame.rectTransform.sizeDelta = slot.Size;
            Color glow = HoverColor;
            glow.a *= Utils.SmoothStep01(slot.Hover);
            slot.Glow.color = glow;
        }
    }

    /// <summary>Keeps the models in step with PEAK's inventory, whatever it was that changed it.</summary>
    private static void FollowItems(Character character)
    {
        Slot heldIn = HeldSlot(character);
        Item item = character.data.currentItem;
        if (hiddenItem && hiddenItem != item)
            Unhide();

        foreach (Slot slot in Slots)
        {
            ItemSlot contents = Contents(character, slot);
            bool empty = contents == null || contents.IsEmpty();
            bool held = slot == heldIn;
            if (slot.Model != null && (empty || contents.prefab != slot.Model.Prefab || !slot.Model.Root))
            {
                slot.Model.Destroy();
                slot.Model = null;
            }
            if (empty)
                continue;

            if (slot.Model == null)
            {
                slot.Model = new ItemModel(contents.prefab);
                slot.InHand = held ? 1f : 0f;
                slot.Arrived = held ? 1f : 0f;
            }
            slot.Arrived = Mathf.MoveTowards(slot.Arrived, 1f, Time.deltaTime / ShrinkTime);
            slot.InHand = Mathf.MoveTowards(slot.InHand, held ? 1f : 0f, Time.deltaTime / (held ? GrowTime : ShrinkTime));
            slot.Model.Look(contents.data, IsHovered(slot));
            if (!held)
                continue;

            slot.HandOffset = item.transform.position - VRRig.Neck;
            slot.HandRotation = item.transform.rotation;
            // The model stands in for the item until it's back to full size.
            if (slot.InHand < 1f && hiddenItem != item)
            {
                hiddenItem = item;
                VRBackpack.SetVisible(item, false);
            }
            else if (slot.InHand >= 1f && hiddenItem)
            {
                Unhide();
            }
        }
        if (heldIn == null && hiddenItem)
            Unhide();
    }

    private static void Unhide()
    {
        if (hiddenItem)
            VRBackpack.SetVisible(hiddenItem, true);
        hiddenItem = null;
    }

    private static void UpdateHover(Character character)
    {
        for (int hand = 0; hand < 2; hand++)
        {
            int now = FindHovered(character, hand);
            if (now >= 0 && now != Hovered[hand])
                Haptics.Pulse(VRInput.Get(hand), 0.2f, 0.02f);
            Hovered[hand] = now;
        }
        foreach (Slot slot in Slots)
            slot.Hover = Mathf.MoveTowards(slot.Hover, IsHovered(slot) ? 1f : 0f, Time.unscaledDeltaTime * 8f);
    }

    private static int FindHovered(Character character, int hand)
    {
        if (shown <= 0.3f || !VRInput.Get(hand).Tracked || VRClimber.IsHolding(hand) || VRBackpack.IsUsing(hand))
            return -1;
        Vector3 position = VRRig.HandPosition(hand);
        Slot mine = HeldSlot(character);
        if (!VRItems.IsIn(hand))
            return VRItems.CanTakeAnother(character, hand) ? Nearest(position, TakeReach, s => s != mine && !IsEmpty(character, s))?.Index ?? -1 : -1;

        Slot over = Nearest(position, StoreReach, _ => true);
        if (over == null || mine == null || !character.data.currentItem.UIData.canPocket)
            return -1;
        return IsEmpty(character, over) ? over.Index : mine.Index;
    }

    /// <summary>Hangs the belt from where the player's neck is right now.</summary>
    public static void Place()
    {
        if (!Attached || !VRRig.InBody)
            return;
        float lowest = VRRig.Origin.y + LowestAboveFloor * VRRig.Scale;
        foreach (Slot slot in Slots)
        {
            Vector3 outward = VRBody.Rotation * Quaternion.Euler(0f, (slot.Place - 1) * Spread, 0f) * Vector3.forward;
            Vector3 position = VRRig.Neck + (outward * Forward + Vector3.down * BelowNeck) * VRRig.Scale;
            slot.Position = position.WithY(Mathf.Max(position.y, lowest));
            Vector3 away = slot.Position - VRRig.Head;
            slot.Rotation = Quaternion.LookRotation(away, outward);

            float swell = 1f + 0.18f * Utils.SmoothStep01(slot.Hover);
            Transform frame = slot.Canvas.transform;
            frame.SetPositionAndRotation(slot.Position, slot.Rotation);
            frame.localScale = Vector3.one * (FrameSize * VRRig.Scale / slot.Units * swell);
            PlaceModel(slot, swell);
        }
    }

    private static void PlaceModel(Slot slot, float swell)
    {
        ItemModel model = slot.Model;
        if (model == null || !model.Root)
            return;
        if (slot.InHand >= 1f)
        {
            model.Place(default, Quaternion.identity, 0f);
            return;
        }

        // Nothing gets bigger by being put away.
        float small = Mathf.Min(ItemSize * VRRig.Scale / model.Size, 1f) * swell * slot.Arrived;
        Quaternion rotation = slot.Rotation * Quaternion.Euler(-14f, 24f, 0f) * model.Turn;
        Vector3 center = slot.Position - slot.Rotation * Vector3.forward * (Float * VRRig.Scale);
        Vector3 position = model.CenterAt(center, rotation, small);

        float t = Utils.SmoothStep01(slot.InHand);
        // Items can't be see-through, so the ones on the belt grow and shrink as it fades.
        float scale = Mathf.Lerp(small * Utils.SmoothStep01(shown), 1f, t);
        if (t > 0f)
        {
            position = Vector3.Lerp(position, VRRig.Neck + slot.HandOffset, t);
            rotation = Quaternion.Slerp(rotation, slot.HandRotation, t);
        }
        model.Place(position, rotation, scale);
    }

    #endregion

    #region Borrowing PEAK's slots

    private static void Attach(GUIManager gui)
    {
        if (gui.items.Length < Slots.Length || gui.items.Take(Slots.Length).Any(i => !i || !i.rectTransform || i.rectTransform != i.transform || !i.icon || !i.fill))
        {
            refused = gui;
            Plugin.Log.LogWarning("PEAK's item slots aren't built the way PeakVR expects, so there won't be a tool belt.");
            return;
        }

        owner = gui;
        shown = 0f;
        looking = false;
        Hovered[0] = Hovered[1] = -1;
        for (int i = 0; i < Slots.Length; i++)
            Slots[i] = Borrow(gui, i);

        // The backpack is a real one in VR, and whatever doesn't fit in a slot is in the player's hand.
        backpackScale = Hide(gui.backpack);
        spareScale = Hide(gui.temporaryItem);
    }

    private static Slot Borrow(GUIManager gui, int index)
    {
        InventoryItemUI frame = gui.items[index];
        RectTransform rect = frame.rectTransform;
        var slot = new Slot { Index = index, Place = index, Frame = frame, OldParent = rect.parent, OldIndex = rect.GetSiblingIndex() };
        // While selected, PEAK draws a slot bigger than it really is.
        slot.Size = frame.startingSizeDelta.x > 1f ? frame.startingSizeDelta : rect.sizeDelta;
        slot.Units = Mathf.Max(frame.startingSizeDelta.x > 1f ? frame.startingSizeDelta.x : rect.rect.width, 1f);

        var host = new GameObject("PeakVR Slot " + index);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, gui.gameObject.scene);
        slot.Canvas = host.AddComponent<Canvas>();
        slot.Canvas.renderMode = RenderMode.WorldSpace;
        slot.Group = host.AddComponent<CanvasGroup>();
        slot.Group.blocksRaycasts = slot.Group.interactable = false;
        ((RectTransform)host.transform).sizeDelta = Vector2.one;
        // PEAK tells which slot is selected by counting siblings, so give each one as many as it had.
        for (int i = 0; i < slot.OldIndex; i++)
            new GameObject("Spacer", typeof(RectTransform)).transform.SetParent(host.transform, false);

        rect.SetParent(host.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
        rect.anchoredPosition3D = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        frame.nameText.gameObject.SetActive(false);
        slot.Glow = Object.Instantiate(frame.fill, frame.fill.transform.parent);
        slot.Glow.name = "PeakVR Glow";
        slot.Glow.transform.SetSiblingIndex(frame.fill.transform.GetSiblingIndex() + 1);
        slot.Glow.transform.localScale = Vector3.one;
        slot.Glow.color = Color.clear;
        slot.Glow.enabled = true;
        // An ordinary layer, so that hands and items in front of a frame cover it.
        SetLayer(rect, 0);
        return slot;
    }

    private static Vector3 Hide(InventoryItemUI unused)
    {
        if (!unused)
            return Vector3.one;
        Vector3 scale = unused.transform.localScale;
        unused.transform.localScale = Vector3.zero;
        return scale;
    }

    private static void SetLayer(Transform root, int layer)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = layer;
    }

    private static void GiveBack()
    {
        // First to last, so that each one's old place is still there to go back to.
        foreach (Slot slot in Slots.OrderBy(s => s.OldIndex))
        {
            if (!slot.Frame || !slot.OldParent)
                continue;
            slot.Frame.transform.SetParent(slot.OldParent, false);
            slot.Frame.transform.SetSiblingIndex(slot.OldIndex);
            slot.Frame.transform.localScale = Vector3.one;
            slot.Frame.nameText.gameObject.SetActive(true);
            slot.Frame.icon.canvasRenderer.SetAlpha(1f);
            slot.Frame.fill.canvasRenderer.SetAlpha(1f);
            if (slot.Frame.selectedSlotIcon)
                slot.Frame.selectedSlotIcon.canvasRenderer.SetAlpha(1f);
            Object.Destroy(slot.Glow.gameObject);
            SetLayer(slot.Frame.transform, VRCanvases.Layer);
        }
        if (owner.backpack)
            owner.backpack.transform.localScale = backpackScale;
        if (owner.temporaryItem)
            owner.temporaryItem.transform.localScale = spareScale;
        Clear();
    }

    private static void Clear()
    {
        Unhide();
        for (int i = 0; i < Slots.Length; i++)
        {
            Slots[i]?.Model?.Destroy();
            if (Slots[i]?.Canvas)
                Object.Destroy(Slots[i].Canvas.gameObject);
            Slots[i] = null;
        }
        owner = null;
        Hovered[0] = Hovered[1] = -1;
    }

    #endregion
}
