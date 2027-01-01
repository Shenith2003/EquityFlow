using System.Globalization;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace EquityFlow;

public sealed partial class Store
{
    // Explicit table allow-list. Only CLR column names are interpolated into SQL.
    // Values, including symbols, dates and notes, are always parameters.
    private static readonly Dictionary<Type, Table> Tables = new()
    {
        [typeof(Portfolio)] = Table.For("Portfolios", () => new Portfolio("")),
        [typeof(Account)] = Table.For("Accounts", () => new Account("")),
        [typeof(Security)] = Table.For("Securities", () => new Security("", "")),
        [typeof(Schedule)] = Table.For("Schedules", () => new Schedule("", default, 0, 0)),
        [typeof(Price)] = Table.For("Prices", () => new Price("", default, 0, "")),
        [typeof(Entry)] = Table.For("Entries", () => new Entry(), "ToAccountId", "ParentId", "Code", "NewCode"),
        [typeof(Item)] = Table.For("Items", () => new Item("", ""), "PortfolioId", "AccountId", "Code")
    };

    private static List<T> Read<T>(SqliteConnection db, SqliteTransaction? tx) where T : Entity
    {
        var map = Tables[typeof(T)];
        var result = new List<T>();
        using var cmd = Cmd(db, tx, map.ReadSql + " ORDER BY rowid");
        using var rows = cmd.ExecuteReader();
        while (rows.Read()) result.Add((T)map.Materialize(rows));
        return result;
    }

    private static Entity? Find(SqliteConnection db, SqliteTransaction tx, Table map, string id)
    {
        using var cmd = Cmd(db, tx, map.ReadSql + " WHERE Id=@v0", id);
        using var rows = cmd.ExecuteReader();
        return rows.Read() ? map.Materialize(rows) : null;
    }

    private sealed class Table
    {
        private readonly Func<Entity> factory;
        private readonly PropertyInfo[] fields, writable;
        private readonly HashSet<string> optional;
        public string Name { get; }
        public string ReadSql { get; }
        public string InsertSql { get; }
        public string UpdateSql { get; }

        public static Table For<T>(string name, Func<T> factory, params string[] optional) where T : Entity =>
            new(name, typeof(T), factory, optional);

        private Table(string name, Type type, Func<Entity> factory, string[] optional)
        {
            Name = name;
            this.factory = factory;
            this.optional = new(optional);
            fields = type.GetProperties().Where(p => p.CanRead && p.CanWrite).ToArray();
            writable = fields.Where(p => p.Name != "Sequence").OrderBy(p => p.Name != "Id").ToArray();
            static string Names(IEnumerable<PropertyInfo> columns) => string.Join(",", columns.Select(p => $"[{p.Name}]"));
            string parameters = string.Join(",", writable.Select((_, i) => $"@v{i}"));
            var assignments = writable.Skip(1).Select((p, i) => $"[{p.Name}]=@v{i + 1}");
            ReadSql = $"SELECT {Names(fields)} FROM {name}";
            InsertSql = $"INSERT INTO {name}({Names(writable)}) VALUES({parameters})";
            UpdateSql = $"UPDATE {name} SET {string.Join(",", assignments)} WHERE Id=@v0";
        }

        public IEnumerable<string> Symbols(Entity row) => writable
            .Where(p => p.Name is "Code" or "NewCode").Select(p => (string)p.GetValue(row)!)
            .Where(code => !string.IsNullOrEmpty(code));

        public object[] Values(Entity row) => writable.Select(p => Encode(p, row)).ToArray();

        private object Encode(PropertyInfo property, Entity row) => property.GetValue(row) switch
        {
            null => DBNull.Value,
            "" when optional.Contains(property.Name) => DBNull.Value,
            decimal amount => amount.ToString(CultureInfo.InvariantCulture),
            DateTime whenRecorded => whenRecorded.ToString("O", CultureInfo.InvariantCulture),
            Enum member when Enum.IsDefined(member.GetType(), member) => member.ToString(),
            Enum => throw new InvalidDataException($"Invalid {property.Name}."),
            bool flag => flag ? 1 : 0,
            var value => value
        };

        public Entity Materialize(SqliteDataReader reader)
        {
            var row = factory();
            for (int i = 0; i < fields.Length; i++)
            {
                var property = fields[i];
                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                object? value;
                if (reader.IsDBNull(i)) value = optional.Contains(property.Name) ? "" : null;
                else if (type == typeof(decimal)) value = decimal.Parse(reader.GetString(i),
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
                else if (type == typeof(DateTime)) value = ParseDate(reader.GetString(i));
                else if (type == typeof(bool)) value = reader.GetBoolean(i);
                else if (type == typeof(int)) value = reader.GetInt32(i);
                else if (type == typeof(long)) value = reader.GetInt64(i);
                else if (type.IsEnum && Enum.IsDefined(type, reader.GetString(i))) value = Enum.Parse(type, reader.GetString(i));
                else if (type == typeof(string)) value = reader.GetString(i);
                else throw new InvalidDataException($"Unknown value for {Name}.{property.Name}.");
                property.SetValue(row, value);
            }
            return row;
        }
    }
}
