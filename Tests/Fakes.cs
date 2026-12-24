using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using VRage;
using VRage.Game.ModAPI.Ingame;

/// <summary>Implements any interface of the game. Only the given members work.</summary>
internal class Fake : RealProxy
{
    public readonly Dictionary<string, Func<object[], object>> Members = new Dictionary<string, Func<object[], object>>();

    public Fake(Type type) : base(type) { }

    public static T Create<T>(Action<Dictionary<string, Func<object[], object>>> setup)
    {
        var fake = new Fake(typeof(T));
        setup(fake.Members);
        return (T)fake.GetTransparentProxy();
    }

    public override IMessage Invoke(IMessage message)
    {
        var call = (IMethodCallMessage)message;
        if (call.MethodName == "GetHashCode")
            return new ReturnMessage(GetHashCode(), null, 0, call.LogicalCallContext, call);
        if (!Members.TryGetValue(call.MethodName, out var member))
            return new ReturnMessage(new NotSupportedException(call.MethodName), call);
        try
        {
            return new ReturnMessage(member(call.Args), null, 0, call.LogicalCallContext, call);
        }
        catch (Exception e)
        {
            return new ReturnMessage(e, call);
        }
    }
}

/// <summary>Inventory with the rules of the game: stacking, limited volume, swapping of slots.</summary>
internal class FakeInventory : IMyInventory
{
    public const double OreVolume = 0.00037;

    public readonly List<MyInventoryItem> Items = new List<MyInventoryItem>();
    public readonly List<MyItemType> Accepted = new List<MyItemType>();
    public bool Connected = true;
    public int Transfers;
    private readonly double _maxVolume;
    private uint _nextId;

    public FakeInventory(double maxVolume) { _maxVolume = maxVolume; }

    public FakeInventory Add(MyItemType type, double amount)
    {
        Put(type, (MyFixedPoint)amount);
        return this;
    }

    public double Amount(MyItemType type) => (double)GetItemAmount(type);
    public string Order => string.Join(" ", Items.Select(i => i.Type.SubtypeId));

    public void Take(MyItemType type, double amount)
    {
        int index = Items.FindIndex(i => i.Type == type);
        Remove(index, (MyFixedPoint)Math.Min(amount, (double)Items[index].Amount));
    }

    private void Put(MyItemType type, MyFixedPoint amount)
    {
        int index = Items.FindIndex(i => i.Type == type);
        if (index < 0)
            Items.Add(new MyInventoryItem(type, _nextId++, amount));
        else
            Items[index] = new MyInventoryItem(type, Items[index].ItemId, Items[index].Amount + amount);
    }

    private void Remove(int index, MyFixedPoint amount)
    {
        MyInventoryItem item = Items[index];
        if (item.Amount <= amount)
            Items.RemoveAt(index);
        else
            Items[index] = new MyInventoryItem(item.Type, item.ItemId, item.Amount - amount);
    }

    public IMyEntity Owner => null;
    public bool IsFull => _maxVolume - (double)CurrentVolume < 0.001;
    public MyFixedPoint CurrentMass => 0;
    public MyFixedPoint MaxVolume => (MyFixedPoint)_maxVolume;
    public MyFixedPoint CurrentVolume => (MyFixedPoint)(Items.Sum(i => (double)i.Amount) * OreVolume);
    public int ItemCount => Items.Count;
    public float VolumeFillFactor => (float)((double)CurrentVolume / _maxVolume);
    public bool CanPutItems => true;
    public bool IsItemAt(int position) => position < Items.Count;

    public MyFixedPoint GetItemAmount(MyItemType type)
    {
        MyFixedPoint sum = 0;
        foreach (MyInventoryItem item in Items)
        {
            if (item.Type == type)
                sum += item.Amount;
        }
        return sum;
    }

    public void GetItems(List<MyInventoryItem> items, Func<MyInventoryItem, bool> filter = null)
    {
        items.AddRange(filter == null ? Items : Items.Where(filter));
    }

    public bool CanTransferItemTo(IMyInventory other, MyItemType type) => Connected && ((FakeInventory)other).Connected;

    public bool TransferItemTo(IMyInventory target, MyInventoryItem item, MyFixedPoint? amount = null)
    {
        return TransferItemTo(target, Items.FindIndex(i => i.ItemId == item.ItemId), null, null, amount);
    }

    public bool TransferItemTo(IMyInventory dst, int source, int? targetIndex = null, bool? stack = null, MyFixedPoint? amount = null)
    {
        Transfers++;
        var target = (FakeInventory)dst;
        if (source < 0 || source >= Items.Count || !CanTransferItemTo(target, Items[source].Type))
            return false;

        if (target == this)
        {
            if (targetIndex == null || Items[targetIndex.Value].Type == Items[source].Type)
                throw new InvalidOperationException("Not covered by the fake");
            (Items[source], Items[targetIndex.Value]) = (Items[targetIndex.Value], Items[source]);
            return true;
        }

        MyInventoryItem item = Items[source];
        double fits = (target._maxVolume - (double)target.CurrentVolume) / OreVolume;
        var moved = MyFixedPoint.Min(MyFixedPoint.Min(amount ?? item.Amount, item.Amount), (MyFixedPoint)Math.Max(0, fits));
        if (moved > 0)
        {
            target.Put(item.Type, moved);
            Remove(source, moved);
        }
        return true;
    }

    public void GetAcceptedItems(List<MyItemType> types, Func<MyItemType, bool> filter = null)
    {
        types.AddRange(filter == null ? Accepted : Accepted.Where(filter));
    }

    public bool ContainItems(MyFixedPoint amount, MyItemType type) => throw new NotSupportedException();
    public MyInventoryItem? GetItemAt(int index) => throw new NotSupportedException();
    public MyInventoryItem? GetItemByID(uint id) => throw new NotSupportedException();
    public MyInventoryItem? FindItem(MyItemType type) => throw new NotSupportedException();
    public bool CanItemsBeAdded(MyFixedPoint amount, MyItemType type) => throw new NotSupportedException();
    public bool TransferItemFrom(IMyInventory source, MyInventoryItem item, MyFixedPoint? amount = null) => throw new NotSupportedException();
    public bool TransferItemFrom(IMyInventory source, int index, int? target = null, bool? stack = null, MyFixedPoint? amount = null) => throw new NotSupportedException();
    public bool IsConnectedTo(IMyInventory other) => throw new NotSupportedException();
}
