using System;
using System.Collections.Generic;
using System.IO;
using ExitGames.Client.Photon;
using PeakVR.Game;
using PeakVR.XR;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace PeakVR.Network;

/// <summary>
/// Shares VR players' heads and hands with everyone else who has PeakVR, in VR or not. It goes straight from player to player, so
/// it doesn't matter whether the host has the mod, and players without it are never sent anything.
/// </summary>
[DefaultExecutionOrder(1001)]
public sealed class HandSync : MonoBehaviour
{
    private const string Property = "PeakVR";
    /// <summary>Raise this whenever the layout of a message changes, so mismatched versions ignore each other.</summary>
    private const int Protocol = 3;
    /// <summary>PEAK uses codes up to 18 and Photon uses 200 and up.</summary>
    private const byte EventCode = 117;
    private const float SendInterval = 1f / 15f;
    private const float MaxReach = 4f;

    [Flags]
    private enum Flags : ushort
    {
        LeftActive = 1, RightActive = 2, LeftAnchored = 4, RightAnchored = 8,
        Item = 16, PackInLeft = 32, PackInRight = 64, LeftHanded = 128, Head = 256
    }

    private readonly List<int> listeners = new();
    private readonly MemoryStream buffer = new();
    private BinaryWriter writer;
    private RaiseEventOptions options;
    private LoadBalancingClient client;
    private float nextSend;
    private float nextCheck;
    private bool wasSending;

    private void Awake() => writer = new BinaryWriter(buffer);

    private void OnDestroy()
    {
        if (client != null)
            client.EventReceived -= Receive;
    }

    private void LateUpdate()
    {
        ScoutArms.TickAll(Time.deltaTime);

        if (client != PhotonNetwork.NetworkingClient)
        {
            if (client != null)
                client.EventReceived -= Receive;
            client = PhotonNetwork.NetworkingClient;
            if (client != null)
                client.EventReceived += Receive;
        }

        if (!PhotonNetwork.InRoom || PhotonNetwork.OfflineMode)
        {
            listeners.Clear();
            nextCheck = 0f;
            return;
        }

        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 1f;
            FindListeners();
        }
        if (listeners.Count > 0 && Time.unscaledTime >= nextSend)
        {
            nextSend = Time.unscaledTime + SendInterval;
            Send();
        }
    }

    private void FindListeners()
    {
        if (!PhotonNetwork.LocalPlayer.CustomProperties.ContainsKey(Property))
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [Property] = Protocol });

        listeners.Clear();
        foreach (Photon.Realtime.Player player in PhotonNetwork.PlayerListOthers)
        {
            if (!player.IsInactive && player.CustomProperties.TryGetValue(Property, out object version) && version is int and Protocol)
                listeners.Add(player.ActorNumber);
        }
    }

    private void Send()
    {
        Character character = Character.localCharacter;
        HandPose left = default, right = default;
        ScoutArms arms = null;
        if (VRSession.Running && VRRig.InBody && character && ScoutArms.TryGet(character, out arms))
        {
            left = arms.Get(0);
            right = arms.Get(1);
        }

        bool sending = left.Active || right.Active || (arms != null && arms.HasHead);
        if (!sending && !wasSending)
            return;

        Flags flags = 0;
        if (left.Active) flags |= Flags.LeftActive;
        if (right.Active) flags |= Flags.RightActive;
        if (left.Anchored) flags |= Flags.LeftAnchored;
        if (right.Anchored) flags |= Flags.RightAnchored;
        if (sending && arms.HasItemPose) flags |= Flags.Item;
        if (sending && arms.PackHand == 0) flags |= Flags.PackInLeft;
        if (sending && arms.PackHand == 1) flags |= Flags.PackInRight;
        if (sending && arms.ItemHand == 0) flags |= Flags.LeftHanded;
        if (sending && arms.HasHead) flags |= Flags.Head;

        buffer.SetLength(0);
        writer.Write((ushort)flags);
        if (left.Active) Write(left);
        if (right.Active) Write(right);
        if (flags.HasFlag(Flags.Item))
        {
            Write(arms.ItemRotation);
            Write(arms.ItemPoint);
        }
        if (flags.HasFlag(Flags.Head)) Write(arms.HeadRotation);
        writer.Flush();

        options ??= new RaiseEventOptions();
        options.TargetActors = listeners.ToArray();
        // Only the goodbye has to arrive. Any other message is out of date before it could be sent again.
        PhotonNetwork.RaiseEvent(EventCode, buffer.ToArray(), options, sending ? SendOptions.SendUnreliable : SendOptions.SendReliable);
        wasSending = sending;
    }

    private void Write(HandPose pose)
    {
        Write(pose.Wrist);
        Write(pose.Rotation);
        writer.Write((byte)(Mathf.Clamp01(pose.Grip) * byte.MaxValue));
        writer.Write((byte)(Mathf.Clamp01(pose.Index) * byte.MaxValue));
    }

    private void Write(Vector3 v)
    {
        writer.Write(v.x);
        writer.Write(v.y);
        writer.Write(v.z);
    }

    private void Write(Quaternion q)
    {
        q = q.normalized;
        writer.Write((short)(q.x * short.MaxValue));
        writer.Write((short)(q.y * short.MaxValue));
        writer.Write((short)(q.z * short.MaxValue));
        writer.Write((short)(q.w * short.MaxValue));
    }

    private static void Receive(EventData message)
    {
        if (message.Code != EventCode || message.CustomData is not byte[] { Length: > 0 and < 128 } data)
            return;
        if (!PlayerHandler.TryGetCharacter(message.Sender, out Character character) || character.IsLocal)
            return;

        try
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            Read(reader, character);
        }
        catch (EndOfStreamException)
        {
            // Cut short, so ignore it. Another is on its way.
        }
    }

    private static void Read(BinaryReader reader, Character character)
    {
        var flags = (Flags)reader.ReadUInt16();
        HandPose left = flags.HasFlag(Flags.LeftActive) ? ReadHand(reader, character, flags.HasFlag(Flags.LeftAnchored)) : default;
        HandPose right = flags.HasFlag(Flags.RightActive) ? ReadHand(reader, character, flags.HasFlag(Flags.RightAnchored)) : default;
        bool item = flags.HasFlag(Flags.Item);
        Quaternion itemRotation = item ? ReadRotation(reader) : Quaternion.identity;
        Vector3 itemPoint = item ? ReadVector(reader) : Vector3.zero;
        bool head = flags.HasFlag(Flags.Head);
        Quaternion headRotation = head ? ReadRotation(reader) : Quaternion.identity;

        ScoutArms arms = ScoutArms.For(character);
        arms.Set(0, left);
        arms.Set(1, right);
        arms.ItemHand = flags.HasFlag(Flags.LeftHanded) ? 0 : 1;
        arms.HasItemPose = item && itemPoint.sqrMagnitude < MaxReach * MaxReach;
        arms.ItemRotation = itemRotation;
        arms.ItemPoint = itemPoint;
        arms.HasHead = head;
        arms.HeadRotation = headRotation;
        arms.PackHand = flags.HasFlag(Flags.PackInLeft) ? 0 : flags.HasFlag(Flags.PackInRight) ? 1 : -1;
    }

    /// <summary>Never trusts what came in: a bad number here would throw that player's scout across the map.</summary>
    private static HandPose ReadHand(BinaryReader reader, Character character, bool anchored)
    {
        Vector3 wrist = ReadVector(reader);
        Quaternion rotation = ReadRotation(reader);
        float grip = reader.ReadByte() / (float)byte.MaxValue, index = reader.ReadByte() / (float)byte.MaxValue;
        Vector3 reach = anchored ? wrist - character.Center : wrist;
        // Written this way round so that NaN fails too.
        bool sane = reach.sqrMagnitude < MaxReach * MaxReach;
        return new HandPose { Active = sane, Anchored = anchored, Wrist = sane ? wrist : Vector3.zero, Rotation = rotation, Grip = grip, Index = index };
    }

    private static Vector3 ReadVector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static Quaternion ReadRotation(BinaryReader reader)
    {
        var q = new Quaternion(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
        float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        return length < 1f ? Quaternion.identity : new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
    }
}
