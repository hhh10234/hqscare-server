using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
#if NAME_KEY_DROP
using System.Reflection;
using Microsoft.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace HQSCare.Infrastructure.UnitTests.Repositories;

internal sealed record ExecutedSqlCommand(
    string CommandText,
    CommandType CommandType,
    IReadOnlyList<(string Name, object? Value)> Parameters);

internal sealed class OfflineSqlConnection(
    Func<ExecutedSqlCommand, int>? nonQueryHandler = null,
    Func<ExecutedSqlCommand, object?>? scalarHandler = null,
    Func<ExecutedSqlCommand, DbDataReader>? readerHandler = null,
    object? contextState = null) : DbConnection
{
    private ConnectionState _state = ConnectionState.Closed;

    public object? ContextState { get; } = contextState;
    public List<ExecutedSqlCommand> Commands { get; } = [];
    public int CommittedTransactionCount { get; private set; }
    public int RolledBackTransactionCount { get; private set; }

    [AllowNull]
    public override string ConnectionString { get; set; } = "Server=offline-unit-test;Database=HQSCare_OfflineTest;Trusted_Connection=True;";

    public override string Database => "HQSCare_OfflineTest";
    public override string DataSource => "offline-unit-test";
    public override string ServerVersion => "17.00.0000";
    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName)
    {
    }

    public override void Close() => _state = ConnectionState.Closed;

    public override void Open() => _state = ConnectionState.Open;

    public override Task OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _state = ConnectionState.Open;
        return Task.CompletedTask;
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        new OfflineSqlTransaction(this, isolationLevel);

    protected override DbCommand CreateDbCommand() =>
        new OfflineSqlCommand(this, nonQueryHandler, scalarHandler, readerHandler);

    internal void RecordCommit() => CommittedTransactionCount++;
    internal void RecordRollback() => RolledBackTransactionCount++;
}

internal sealed class OfflineSqlTransaction(OfflineSqlConnection connection, IsolationLevel isolationLevel) : DbTransaction
{
    private bool _completed;

    public override IsolationLevel IsolationLevel { get; } = isolationLevel;
    protected override DbConnection DbConnection => connection;

    public override void Commit()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        connection.RecordCommit();
    }

    public override Task CommitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Commit();
        return Task.CompletedTask;
    }

    public override void Rollback()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        connection.RecordRollback();
    }

    public override Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Rollback();
        return Task.CompletedTask;
    }
}

internal sealed class OfflineSqlCommand(
    OfflineSqlConnection connection,
    Func<ExecutedSqlCommand, int>? nonQueryHandler,
    Func<ExecutedSqlCommand, object?>? scalarHandler,
    Func<ExecutedSqlCommand, DbDataReader>? readerHandler) : DbCommand
{
    private readonly OfflineSqlParameterCollection _parameters = new();

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; } = 30;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get; set; } = connection;
    protected override DbParameterCollection DbParameterCollection => _parameters;
    protected override DbTransaction? DbTransaction { get; set; }

    public override void Cancel()
    {
    }

    public override void Prepare()
    {
    }

    public override int ExecuteNonQuery()
    {
        var recorded = Snapshot();
        connection.Commands.Add(recorded);
        if (recorded.CommandType == CommandType.StoredProcedure
            && string.Equals(recorded.CommandText, "sp_getapplock", StringComparison.OrdinalIgnoreCase))
        {
            var returnParam = _parameters.Cast<DbParameter>()
                .FirstOrDefault(p => p.Direction == ParameterDirection.ReturnValue);
            if (returnParam is not null)
            {
                returnParam.Value = 0;
            }

            return 0;
        }

        return nonQueryHandler is not null ? nonQueryHandler(recorded) : 0;
    }

    public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteNonQuery());
    }

    public override object? ExecuteScalar()
    {
        var recorded = Snapshot();
        connection.Commands.Add(recorded);
        return scalarHandler is not null ? scalarHandler(recorded) : null;
    }

    public override Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteScalar());
    }

    protected override DbParameter CreateDbParameter() => new SqlParameter();

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        var recorded = Snapshot();
        connection.Commands.Add(recorded);
        return readerHandler is not null
            ? readerHandler(recorded)
            : OfflineSqlDataReader.Empty();
    }

    protected override Task<DbDataReader> ExecuteDbDataReaderAsync(
        CommandBehavior behavior,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ExecuteDbDataReader(behavior));
    }

    private ExecutedSqlCommand Snapshot()
    {
        var parameters = _parameters.Cast<DbParameter>()
            .Select(p => (p.ParameterName, p.Value))
            .ToArray();
        return new ExecutedSqlCommand(CommandText, CommandType, parameters);
    }
}

internal sealed class OfflineSqlParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _items = [];

    public override int Count => _items.Count;
    public override object SyncRoot => ((ICollection)_items).SyncRoot;

    public override int Add(object value)
    {
        _items.Add((DbParameter)value);
        return _items.Count - 1;
    }

    public override void AddRange(Array values)
    {
        foreach (var value in values)
        {
            _items.Add((DbParameter)value!);
        }
    }

    public override void Clear() => _items.Clear();
    public override bool Contains(object value) => _items.Contains((DbParameter)value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _items.GetEnumerator();
    public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
    public override int IndexOf(string parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);
    public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
    public override void Remove(object value) => _items.Remove((DbParameter)value);
    public override void RemoveAt(int index) => _items.RemoveAt(index);
    public override void RemoveAt(string parameterName)
    {
        var idx = IndexOf(parameterName);
        if (idx >= 0)
        {
            _items.RemoveAt(idx);
        }
    }

    protected override DbParameter GetParameter(int index) => _items[index];
    protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
    protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
    protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = value;
}

internal sealed class OfflineSqlDataReader(
    IReadOnlyList<string> columnNames,
    IReadOnlyList<Type> fieldTypes,
    IReadOnlyList<object?[]> rows) : DbDataReader
{
    private int _rowIndex = -1;

    public static OfflineSqlDataReader Empty() => new([], [], []);

    public static OfflineSqlDataReader SingleInt(string columnName, int value) =>
        new([columnName], [typeof(int)], [[value]]);

    public static OfflineSqlDataReader SingleRowVersion() =>
        new(["RowVersion"], [typeof(byte[])], [[new byte[] { 1, 0, 0, 0, 0, 0, 0, 1 }]]);

    public static OfflineSqlDataReader SingleStringOrEmpty(string columnName, string? value) =>
        value is null
            ? new([columnName], [typeof(string)], [])
            : new([columnName], [typeof(string)], [[value]]);

    public override int FieldCount => columnNames.Count;
    public override int RecordsAffected => -1;
    public override bool HasRows => rows.Count > 0;
    public override bool IsClosed => false;
    public override int Depth => 0;

    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(GetOrdinal(name));

    public override bool GetBoolean(int ordinal) => (bool)GetValue(ordinal);
    public override byte GetByte(int ordinal) => (byte)GetValue(ordinal);
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => 0;
    public override char GetChar(int ordinal) => (char)GetValue(ordinal);
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => 0;
    public override string GetDataTypeName(int ordinal) => fieldTypes[ordinal].Name;
    public override DateTime GetDateTime(int ordinal) => (DateTime)GetValue(ordinal);
    public override decimal GetDecimal(int ordinal) => (decimal)GetValue(ordinal);
    public override double GetDouble(int ordinal) => (double)GetValue(ordinal);
    public override Type GetFieldType(int ordinal) => fieldTypes[ordinal];
    public override float GetFloat(int ordinal) => (float)GetValue(ordinal);
    public override Guid GetGuid(int ordinal) => (Guid)GetValue(ordinal);
    public override short GetInt16(int ordinal) => (short)GetValue(ordinal);
    public override int GetInt32(int ordinal) => (int)GetValue(ordinal);
    public override long GetInt64(int ordinal) => (long)GetValue(ordinal);
    public override string GetName(int ordinal) => columnNames[ordinal];
    public override int GetOrdinal(string name)
    {
        for (var i = 0; i < columnNames.Count; i++)
        {
            if (string.Equals(columnNames[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(name), name, "Column not found.");
    }

    public override string GetString(int ordinal) => (string)GetValue(ordinal);
    public override object GetValue(int ordinal) => rows[_rowIndex][ordinal] ?? DBNull.Value;
    public override int GetValues(object[] values)
    {
        var count = Math.Min(values.Length, FieldCount);
        for (var i = 0; i < count; i++)
        {
            values[i] = GetValue(i);
        }

        return count;
    }

    public override bool IsDBNull(int ordinal) => rows[_rowIndex][ordinal] is null or DBNull;
    public override bool NextResult() => false;

    public override bool Read()
    {
        if (_rowIndex + 1 >= rows.Count)
        {
            return false;
        }

        _rowIndex++;
        return true;
    }

    public override IEnumerator GetEnumerator() => new DbEnumerator(this);
}

#if NAME_KEY_DROP
internal static class SqlExceptionTestFactory
{
    public static SqlException CreateUniqueViolation(int sqlNumber, string objectName, string indexName)
    {
        if (sqlNumber is not (2601 or 2627))
        {
            throw new ArgumentOutOfRangeException(nameof(sqlNumber), sqlNumber, "Only SQL error numbers 2601 and 2627 are supported.");
        }

        var message = sqlNumber == 2601
            ? $"Cannot insert duplicate key row in object '{objectName}' with unique index '{indexName}'. The duplicate key value is (0x610001)."
            : $"Violation of UNIQUE KEY constraint '{indexName}'. Cannot insert duplicate key in object '{objectName}'. The duplicate key value is (0x610001).";

        var errorCtor = typeof(SqlError).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            [typeof(int), typeof(byte), typeof(byte), typeof(string), typeof(string), typeof(string), typeof(int), typeof(Exception)])
            ?? throw new InvalidOperationException("Unable to locate internal SqlError constructor.");

        var sqlError = (SqlError)errorCtor.Invoke([sqlNumber, (byte)1, (byte)14, "offline-unit-test", message, string.Empty, 1, null]);

        var collectionCtor = typeof(SqlErrorCollection).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)
            ?? throw new InvalidOperationException("Unable to locate internal SqlErrorCollection constructor.");
        var collection = (SqlErrorCollection)collectionCtor.Invoke(null);

        var addMethod = typeof(SqlErrorCollection).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(SqlError)])
            ?? throw new InvalidOperationException("Unable to locate internal SqlErrorCollection.Add method.");
        addMethod.Invoke(collection, [sqlError]);

        var createException = typeof(SqlException).GetMethod(
            "CreateException",
            BindingFlags.Static | BindingFlags.NonPublic,
            [typeof(SqlErrorCollection), typeof(string)])
            ?? throw new InvalidOperationException("Unable to locate internal SqlException.CreateException method.");

        return (SqlException)createException.Invoke(null, [collection, "17.00.0000"])!;
    }
}
#endif
