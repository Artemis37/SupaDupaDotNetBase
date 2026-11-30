using System.Data;

namespace Database.Seeder.Sql;

/// <summary>
/// Minimal <see cref="IDataReader"/> over generated rows, so <c>SqlBulkCopy</c> streams them to the server without
/// building a DataTable. The generator may reuse one row array: SqlBulkCopy reads a row's values before asking for the next.
/// A null value is sent as SQL NULL.
/// </summary>
internal sealed class RowReader : IDataReader
{
    private readonly IEnumerator<object?[]> _rows;
    private readonly string[] _columns;
    private object?[] _current = [];

    public RowReader(IEnumerable<object?[]> rows, string[] columns)
    {
        _rows = rows.GetEnumerator();
        _columns = columns;
    }

    public long RowsRead { get; private set; }

    public int FieldCount => _columns.Length;

    public bool Read()
    {
        if (!_rows.MoveNext()) return false;
        _current = _rows.Current;
        RowsRead++;
        return true;
    }

    public object GetValue(int i) => _current[i] ?? DBNull.Value;

    public bool IsDBNull(int i) => _current[i] is null;

    public string GetName(int i) => _columns[i];

    public int GetOrdinal(string name) => Array.IndexOf(_columns, name);

    public Type GetFieldType(int i) => _current[i]?.GetType() ?? typeof(object);

    public int GetValues(object[] values)
    {
        int count = Math.Min(values.Length, _columns.Length);
        for (int i = 0; i < count; i++) values[i] = GetValue(i);
        return count;
    }

    public object this[int i] => GetValue(i);
    public object this[string name] => GetValue(GetOrdinal(name));

    public bool GetBoolean(int i) => (bool)GetValue(i);
    public byte GetByte(int i) => (byte)GetValue(i);
    public char GetChar(int i) => (char)GetValue(i);
    public DateTime GetDateTime(int i) => (DateTime)GetValue(i);
    public decimal GetDecimal(int i) => (decimal)GetValue(i);
    public double GetDouble(int i) => (double)GetValue(i);
    public float GetFloat(int i) => (float)GetValue(i);
    public Guid GetGuid(int i) => (Guid)GetValue(i);
    public short GetInt16(int i) => (short)GetValue(i);
    public int GetInt32(int i) => (int)GetValue(i);
    public long GetInt64(int i) => (long)GetValue(i);
    public string GetString(int i) => (string)GetValue(i);
    public string GetDataTypeName(int i) => GetFieldType(i).Name;

    public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public long GetChars(int i, long fieldOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();
    public IDataReader GetData(int i) => throw new NotSupportedException();
    public DataTable? GetSchemaTable() => null;

    public int Depth => 0;
    public bool IsClosed { get; private set; }
    public int RecordsAffected => -1;
    public bool NextResult() => false;

    public void Close()
    {
        IsClosed = true;
        _rows.Dispose();
    }

    public void Dispose() => Close();
}
