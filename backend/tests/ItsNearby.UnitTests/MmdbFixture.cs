using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ItsNearby.UnitTests;

/// <summary>
/// Writes a small MaxMind DB file (format 2.0, IPv6 tree, 24-bit records) for the DB-IP adapter tests, so they run on
/// a database with known records instead of the 60 MB DB-IP download. IPv4 networks sit at ::a.b.c.d, where readers
/// look IPv4 addresses up. Networks must not overlap. Values: string, double, ushort, uint, ulong, map, array.
/// </summary>
internal static class MmdbFixture
{
    private const int RecordSizeBits = 24;
    private const int AddressBits = 128;
    private const int Ipv4OffsetBits = 96;
    private static readonly byte[] MetadataMarker = [0xAB, 0xCD, 0xEF, .. "MaxMind.com"u8];

    public static byte[] Build(string databaseType,
        IEnumerable<(string Network, Dictionary<string, object> Record)> entries)
    {
        var root = new Node();
        var data = new MemoryStream();
        var dataOffsets = new List<int>();
        foreach (var (network, record) in entries)
        {
            dataOffsets.Add((int)data.Position);
            Write(data, record);
            Insert(root, IPNetwork.Parse(network), dataOffsets.Count - 1);
        }

        var nodes = Numbered(root);
        var file = new MemoryStream();
        foreach (var node in nodes)
        {
            WriteRecord(file, ValueOf(node.Left, node.LeftData, nodes, dataOffsets));
            WriteRecord(file, ValueOf(node.Right, node.RightData, nodes, dataOffsets));
        }
        file.Write(new byte[16]);
        data.WriteTo(file);
        file.Write(MetadataMarker);
        Write(file, new Dictionary<string, object>
        {
            ["binary_format_major_version"] = (ushort)2,
            ["binary_format_minor_version"] = (ushort)0,
            ["build_epoch"] = (ulong)1_764_892_800,
            ["database_type"] = databaseType,
            ["description"] = new Dictionary<string, object> { ["en"] = "itsNearby test database" },
            ["ip_version"] = (ushort)6,
            ["languages"] = new object[] { "en" },
            ["node_count"] = (uint)nodes.Count,
            ["record_size"] = (ushort)RecordSizeBits
        });
        return file.ToArray();
    }

    private static void Insert(Node root, IPNetwork network, int dataIndex)
    {
        var isIpv4 = network.BaseAddress.AddressFamily == AddressFamily.InterNetwork;
        var address = isIpv4 ? new byte[12].Concat(network.BaseAddress.GetAddressBytes()).ToArray()
            : network.BaseAddress.GetAddressBytes();
        var prefixBits = network.PrefixLength + (isIpv4 ? Ipv4OffsetBits : 0);
        var node = root;
        for (var bit = 0; bit < prefixBits - 1; bit++)
            node = IsSet(address, bit) ? node.Right ??= new Node() : node.Left ??= new Node();
        if (IsSet(address, prefixBits - 1)) node.RightData = dataIndex;
        else node.LeftData = dataIndex;
    }

    private static bool IsSet(byte[] address, int bit) => (address[bit / 8] & (0x80 >> (bit % 8))) != 0;

    private static List<Node> Numbered(Node root)
    {
        var nodes = new List<Node>();
        var pending = new Queue<Node>([root]);
        while (pending.TryDequeue(out var node))
        {
            node.Number = nodes.Count;
            nodes.Add(node);
            if (node.Left is not null) pending.Enqueue(node.Left);
            if (node.Right is not null) pending.Enqueue(node.Right);
        }
        return nodes;
    }

    /// <summary>
    /// A child node's number, a data pointer (node count + 16 + offset), or the node count for "no data".
    /// </summary>
    private static int ValueOf(Node? child, int? dataIndex, List<Node> nodes, List<int> dataOffsets) =>
        child is not null ? child.Number
        : dataIndex is { } index ? nodes.Count + 16 + dataOffsets[index]
        : nodes.Count;

    private static void WriteRecord(Stream file, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        file.Write(bytes[1..]);
    }

    private static void Write(Stream stream, object value)
    {
        switch (value)
        {
            case string text:
                var utf8 = Encoding.UTF8.GetBytes(text);
                WriteControl(stream, 2, utf8.Length);
                stream.Write(utf8);
                break;
            case double number:
                WriteControl(stream, 3, 8);
                WriteBigEndian(stream, BitConverter.DoubleToUInt64Bits(number), 8);
                break;
            case ushort number:
                WriteControl(stream, 5, 2);
                WriteBigEndian(stream, number, 2);
                break;
            case uint number:
                WriteControl(stream, 6, 4);
                WriteBigEndian(stream, number, 4);
                break;
            case ulong number:
                WriteControl(stream, 9, 8);
                WriteBigEndian(stream, number, 8);
                break;
            case Dictionary<string, object> map:
                WriteControl(stream, 7, map.Count);
                foreach (var (key, item) in map)
                {
                    Write(stream, key);
                    Write(stream, item);
                }
                break;
            case object[] array:
                WriteControl(stream, 11, array.Length);
                foreach (var item in array) Write(stream, item);
                break;
            default:
                throw new NotSupportedException($"MMDB fixture can't write {value.GetType().Name}.");
        }
    }

    /// <summary>
    /// Types 1–7 sit in the control byte; 8 and up are "extended": 0 there, then type − 7 in the next byte.
    /// </summary>
    private static void WriteControl(Stream stream, int type, int size)
    {
        if (size >= 29) throw new NotSupportedException("MMDB fixture values must be shorter than 29.");
        stream.WriteByte((byte)((type <= 7 ? type : 0) << 5 | size));
        if (type > 7) stream.WriteByte((byte)(type - 7));
    }

    private static void WriteBigEndian(Stream stream, ulong value, int byteCount)
    {
        for (var shift = (byteCount - 1) * 8; shift >= 0; shift -= 8)
            stream.WriteByte((byte)(value >> shift));
    }

    private sealed class Node
    {
        public Node? Left;
        public Node? Right;
        public int? LeftData;
        public int? RightData;
        public int Number;
    }
}
