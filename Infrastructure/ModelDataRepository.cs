using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Репозиторий базы данных SQLite: доступ к данным системы с помощью
    /// параметризованных SQL-запросов. Работает с существующим файлом БД.
    /// </summary>
    public sealed class ModelDataRepository : IModelDataRepository,
        IMandatoryPositionRepository, IControlPointNodeRepository
    {
        /// <summary>
        /// Сообщение об отсутствии файла БД.
        /// </summary>
        private const string MissingDatabaseMessage =
            "Не найден файл базы данных";

        /// <summary>
        /// Сообщение об отсутствии таблиц системы в БД
        /// </summary>
        private const string MissingTablesMessage =
            "База данных не содержит таблиц системы";

        /// <summary>
        /// Формат хранения даты и времени (ISO 8601)
        /// </summary>
        private const string DateTimeFormat = "yyyy-MM-dd HH:mm:ss";

        /// <summary>
        /// Полный путь к файлу БД
        /// </summary>
        public string DatabasePath { get; }

        /// <summary>
        /// Таблицы БД, с которыми работает система
        /// </summary>
        private static readonly string[] _requiredTables =
        {
            "Power_system",
            "Control_point",
            "Node",
            "Device",
            "Controlled_device",
            "Switched_device",
            "Generator",
            "Efficiency_table",
            "Voltage_schedule",
            "Node_voltage",
            "Device_mode"
        };

        /// <summary>
        /// Строка подключения к БД.
        /// </summary>
        private readonly string _connectionString;

        /// <summary>
        /// Создает репозиторий.
        /// </summary>
        /// <param name="databasePath">Путь к файлу БД</param>
        public ModelDataRepository(string databasePath)
        {
            if (string.IsNullOrWhiteSpace(databasePath))
            {
                throw new ArgumentException("Не задан путь к файлу " +
                    "базы данных", nameof(databasePath));
            }

            DatabasePath = Path.GetFullPath(databasePath);
            SqliteConnectionStringBuilder builder =
                new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWrite
            };
            _connectionString = builder.ToString();
        }

        /// <inheritdoc />
        public void CheckDatabase()
        {
            if (!File.Exists(DatabasePath))
            {
                throw new VrdoException(MissingDatabaseMessage, DatabasePath);
            }

            HashSet<string> tables = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = ("SELECT name FROM sqlite_master " +
                        "WHERE type = 'table'");
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            tables.Add(reader.GetString(0));
                        }
                    }
                }
            }

            List<string> missing = _requiredTables.Where(table =>
                !tables.Contains(table)).ToList();

            if (missing.Count > 0)
            {
                throw new VrdoException(MissingTablesMessage, DatabasePath +
                    Environment.NewLine + "Нет таблиц: " +
                    string.Join(", ", missing));
            }
        }

        /// <inheritdoc />
        public IReadOnlyList<PowerSystem> GetPowerSystems()
        {
            List<PowerSystem> result = new List<PowerSystem>();

            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = ("SELECT id_ps, name_ps FROM " +
                        "Power_system ORDER BY id_ps");
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result.Add(new PowerSystem(reader.GetInt32(0),
                                reader.GetString(1)));
                        }
                    }
                }
            }
            return result;
        }

        /// <inheritdoc />
        public IReadOnlyList<ControlPoint> GetControlPoints()
        {
            List<(int Id, int PowerSystemId, string Name)> controlPoints =
                new List<(int Id, int PowerSystemId, string Name)>();

            Dictionary<int, List<ControlPointNode>> nodes =
                new Dictionary<int, List<ControlPointNode>>();

            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT cp.id_cp, cp.id_ps, " +
                        "cp.name_cp, n.id_node, n.is_main " +
                        "FROM Control_point cp LEFT JOIN Node n " +
                        "ON n.id_cp = cp.id_cp ORDER BY cp.id_cp, n.id_node";
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            int id = reader.GetInt32(0);
                            List<ControlPointNode>? list;

                            if (!nodes.TryGetValue(id, out list))
                            {
                                list = new List<ControlPointNode>();
                                nodes[id] = list;
                                controlPoints.Add((id, reader.GetInt32(1),
                                    reader.GetString(2)));
                            }

                            if (!reader.IsDBNull(3))
                            {
                                list.Add(new ControlPointNode(
                                    reader.GetInt32(3),
                                    reader.GetInt32(4) == 1));
                            }
                        }
                    }
                }
            }

            return controlPoints.Select(item => new ControlPoint(item.Id,
                item.PowerSystemId, item.Name, nodes[item.Id])).ToList();
        }

        /// <inheritdoc />
        public IReadOnlyList<Device> GetDevices()
        {
            List<Device> result = new List<Device>();

            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText =
                        "SELECT d.id_dev, d.type_dev, d.name_dev, " +
                        "c.num_node, s.num_reactor, s.kind_sd, g.num_node " +
                        "FROM Device d LEFT JOIN Controlled_device c " +
                        "ON c.id_dev = d.id_dev LEFT JOIN Switched_device s " +
                        "ON s.id_dev = d.id_dev LEFT JOIN Generator g " +
                        "ON g.id_dev = d.id_dev ORDER BY d.id_dev";
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            Device? device = ReadDevice(reader);
                            if (device != null)
                            {
                                result.Add(device);
                            }
                        }
                    }
                }
            }
            return result;
        }

        /// <inheritdoc />
        public IReadOnlyList<EfficiencyEntry> GetEfficiencyEntries()
        {
            List<EfficiencyEntry> result = new List<EfficiencyEntry>();
            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText =
                        "SELECT id_cp, id_dev, priority, priority_pur " +
                        "FROM Efficiency_table " +
                        "ORDER BY id_cp, priority, priority_pur";
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result.Add(new EfficiencyEntry(reader.GetInt32(0),
                                reader.GetInt32(1),
                                reader.IsDBNull(2)
                                    ? (int? )null
                                    : reader.GetInt32(2),
                                reader.IsDBNull(3)
                                    ? (int? )null
                                    : reader.GetInt32(3)));
                        }
                    }
                }
            }

            return result;
        }

        /// <inheritdoc />
        public Device AddDevice(DeviceType type, string name, int number,
            SwitchedDeviceKind? switchedKind)
        {
            Device template = new Device(0, type, name, number, switchedKind);
            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteTransaction transaction =
                    connection.BeginTransaction())
                {
                    long id;
                    using (SqliteCommand insert = CreateCommand(connection,
                        transaction, ("INSERT INTO Device (type_dev, name_dev) " +
                            "VALUES ($type, $name); SELECT last_insert_rowid()")))
                    {
                        insert.Parameters.AddWithValue("$type", template.TypeName);
                        insert.Parameters.AddWithValue("$name", template.Name);
                        id = Convert.ToInt64(insert.ExecuteScalar(),
                            CultureInfo.InvariantCulture);
                    }

                    string sql;
                    switch (type)
                    {
                        case DeviceType.Controlled:
                        {
                            sql = ("INSERT INTO Controlled_device " +
                                "(id_dev, num_node) VALUES ($id, $number)");
                            break;
                        }
                        case DeviceType.Switched:
                        {
                            sql = ("INSERT INTO Switched_device " +
                                "(id_dev, num_reactor, kind_sd) VALUES " +
                                "($id, $number, $kind)");
                            break;
                        }
                        default:
                        {
                            sql = ("INSERT INTO Generator (id_dev, num_node) " +
                                    "VALUES ($id, $number)");
                            break;
                        }
                    }

                    using (SqliteCommand subtype = CreateCommand(connection,
                        transaction, sql))
                    {
                        subtype.Parameters.AddWithValue("$id", id);
                        subtype.Parameters.AddWithValue("$number", number);

                        if (type == DeviceType.Switched)
                        {
                            subtype.Parameters.AddWithValue("$kind",
                                template.IsCapacitorBank
                                    ? DeviceNames.CapacitorBank
                                    : DeviceNames.Reactor);
                        }
                        subtype.ExecuteNonQuery();
                    }

                    transaction.Commit();
                    return new Device((int)id, type, template.Name, number,
                        template.SwitchedKind);
                }
            }
        }

        /// <inheritdoc />
        public void SaveEfficiencyTable(int controlPointId,
            IReadOnlyList<DevicePriority> priorities)
        {
            if (priorities == null)
            {
                throw new ArgumentNullException(nameof(priorities));
            }

            using (SqliteConnection connection = OpenConnection())
            {
                using (SqliteTransaction transaction =
                    connection.BeginTransaction())
                {
                    Dictionary<int, bool> existing =
                        new Dictionary<int, bool>();
                    using (SqliteCommand select = CreateCommand(connection,
                        transaction, ("SELECT id_dev, priority_pur " +
                            "FROM Efficiency_table WHERE id_cp = $cp")))
                    {
                        select.Parameters.AddWithValue("$cp", controlPointId);
                        using (SqliteDataReader reader = select.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                existing[reader.GetInt32(0)] = !reader.IsDBNull(1);
                            }
                        }
                    }

                    using (SqliteCommand shift = CreateCommand(connection,
                        transaction, ("UPDATE Efficiency_table " +
                            "SET priority = -priority " +
                            "WHERE id_cp = $cp AND priority IS NOT NULL")))
                    {
                        shift.Parameters.AddWithValue("$cp", controlPointId);
                        shift.ExecuteNonQuery();
                    }

                    HashSet<int> kept = new HashSet<int>(priorities.Select(
                        item => item.DeviceId));
                    foreach (KeyValuePair<int, bool> pair in existing.Where(
                        item => !kept.Contains(item.Key)))
                    {
                        string sql = pair.Value
                            ? ("UPDATE Efficiency_table SET priority = NULL " +
                                "WHERE id_cp = $cp AND id_dev = $dev")
                            : ("DELETE FROM Efficiency_table " +
                                "WHERE id_cp = $cp AND id_dev = $dev");
                        using (SqliteCommand remove =
                            CreateCommand(connection, transaction, sql))
                        {
                            remove.Parameters.AddWithValue("$cp", controlPointId);
                            remove.Parameters.AddWithValue("$dev", pair.Key);
                            remove.ExecuteNonQuery();
                        }
                    }

                    using (SqliteCommand upsert = CreateCommand(connection,
                        transaction, ("INSERT INTO Efficiency_table " +
                            "(id_cp, id_dev, priority, priority_pur) " +
                            "VALUES ($cp, $dev, $priority, NULL) " +
                            "ON CONFLICT (id_cp, id_dev) " +
                            "DO UPDATE SET priority = excluded.priority")))
                    {
                        SqliteParameter cp = upsert.Parameters.Add(
                            "$cp", SqliteType.Integer);
                        SqliteParameter dev = upsert.Parameters.Add(
                            "$dev", SqliteType.Integer);
                        SqliteParameter priority = upsert.Parameters.Add(
                            "$priority", SqliteType.Integer);
                        foreach (DevicePriority item in priorities)
                        {
                            cp.Value = controlPointId;
                            dev.Value = item.DeviceId;
                            priority.Value = item.Priority;
                            upsert.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                }
            }
        }

        /// <inheritdoc />
        public IReadOnlyList<VoltageBounds> GetVoltageSchedule()
        {
            List<VoltageBounds> result = new List<VoltageBounds>();
            using (SqliteConnection connection = OpenConnection())
            {
                EnsureScheduleDateColumn(connection);
                using (SqliteCommand command = connection.CreateCommand())
                {
                    command.CommandText = ("SELECT id_cp, hour, u_low, " +
                        "u_high, received_at, schedule_date " +
                        "FROM Voltage_schedule ORDER BY id_cp, hour");
                    using (SqliteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result.Add(
                                new VoltageBounds(reader.GetInt32(0),
                                reader.GetInt32(1), reader.GetDouble(2),
                                reader.GetDouble(3),
                                ParseDateTime(reader.GetString(4)),
                                reader.IsDBNull(5)
                                    ? null
                                    : DateTime.ParseExact(reader.GetString(5),
                                "yyyy-MM-dd", CultureInfo.InvariantCulture)));
                        }
                    }
                }
            }
            return result;
        }

        /// <inheritdoc />
        public void SaveVoltageSchedule(IReadOnlyList<VoltageBounds> bounds)
        {
            if (bounds == null)
            {
                throw new ArgumentNullException(nameof(bounds));
            }

            using (SqliteConnection connection = OpenConnection())
            {
                EnsureScheduleDateColumn(connection);
                using (SqliteTransaction transaction =
                    connection.BeginTransaction())
                {
                    using (SqliteCommand command = CreateCommand(connection,
                        transaction, ("INSERT INTO Voltage_schedule " +
                            "(id_cp, hour, u_low, u_high, received_at, schedule_date) " +
                            "VALUES ($cp, $hour, $low, $high, $received, $date) " +
                            "ON CONFLICT (id_cp, hour) " +
                            "DO UPDATE SET u_low = excluded.u_low, " +
                            "u_high = excluded.u_high, " +
                            "received_at = excluded.received_at, " +
                            "schedule_date = excluded.schedule_date")))
                    {
                        SqliteParameter cp = command.Parameters.Add(
                            "$cp", SqliteType.Integer);
                        SqliteParameter hour = command.Parameters.Add(
                            "$hour", SqliteType.Integer);
                        SqliteParameter low = command.Parameters.Add(
                            "$low", SqliteType.Real);
                        SqliteParameter high = command.Parameters.Add(
                            "$high", SqliteType.Real);
                        SqliteParameter received = command.Parameters.Add(
                            "$received", SqliteType.Text);
                        SqliteParameter date = command.Parameters.Add(
                            "$date", SqliteType.Text);

                        foreach (VoltageBounds item in bounds)
                        {
                            cp.Value = item.ControlPointId;
                            hour.Value = item.Hour;
                            low.Value = item.LowerBound;
                            high.Value = item.UpperBound;
                            received.Value = item.ReceivedAt.ToString(
                                DateTimeFormat, CultureInfo.InvariantCulture);
                            date.Value = item.ScheduleDate.HasValue
                                ? item.ScheduleDate.Value.ToString(
                                    "yyyy-MM-dd", CultureInfo.InvariantCulture)
                                : DBNull.Value;

                            command.ExecuteNonQuery();
                        }
                        transaction.Commit();
                    }
                }
            }
        }

        /// <inheritdoc />
        public void SaveRegime(IReadOnlyList<NodeVoltage> voltages,
            IReadOnlyList<DeviceMode> modes)
        {
            if (voltages == null)
            {
                throw new ArgumentNullException(nameof(voltages));
            }

            if (modes == null)
            {
                throw new ArgumentNullException(nameof(modes));
            }

            using (SqliteConnection connection = OpenConnection())
            {
                EnsurePositionColumn(connection);
                bool hasActivePower = HasColumn(connection, "p_gen");
                using (SqliteTransaction transaction =
                    connection.BeginTransaction())
                {
                    using (var backup = CreateCommand(connection, transaction,
                        ("CREATE TEMP TABLE _mandatory_backup AS " +
                        "SELECT id_dev,hour,position_dev " +
                        "FROM Device_mode WHERE position_dev<>2")))
                    {
                        backup.ExecuteNonQuery();
                    }

                    using (SqliteCommand delete = CreateCommand(connection,
                        transaction, ("DELETE FROM Node_voltage; " +
                            "DELETE FROM Device_mode;")))
                    {
                        delete.ExecuteNonQuery();
                    }

                    using (SqliteCommand insert = CreateCommand(connection,
                        transaction, ("INSERT INTO Node_voltage " +
                            "(id_node, hour, u_node) " +
                            "VALUES ($node, $hour, $voltage)")))
                    {
                        SqliteParameter node = insert.Parameters.Add(
                            "$node", SqliteType.Integer);
                        SqliteParameter hour = insert.Parameters.Add(
                            "$hour", SqliteType.Integer);
                        SqliteParameter voltage = insert.Parameters.Add(
                            "$voltage", SqliteType.Real);

                        foreach (NodeVoltage item in voltages)
                        {
                            node.Value = item.NodeNumber;
                            hour.Value = item.Hour;
                            voltage.Value = item.Voltage;
                            insert.ExecuteNonQuery();
                        }
                    }

                    using (SqliteCommand insert = CreateCommand(connection,
                        transaction, ("INSERT INTO Device_mode " +
                            "(id_dev,hour,is_on,q_dev,q_min,q_max," +
                            "u_set,is_fixed,position_dev") +
                            (hasActivePower ? ",p_gen" : "") + (") " +
                            "VALUES ($dev,$hour,$on,$q,$qmin,$qmax,$u,$fixed, " +
                            "COALESCE((SELECT position_dev " +
                            "FROM _mandatory_backup " +
                            "WHERE id_dev=$dev AND hour=$hour),2)") +
                            (hasActivePower ? ",$p" : "") + ")"))
                    {
                        SqliteParameter dev = insert.Parameters.Add(
                            "$dev", SqliteType.Integer);
                        SqliteParameter hour = insert.Parameters.Add(
                            "$hour", SqliteType.Integer);
                        SqliteParameter isOn = insert.Parameters.Add(
                            "$on", SqliteType.Integer);
                        SqliteParameter q = insert.Parameters.Add(
                            "$q", SqliteType.Real);
                        SqliteParameter qmin = insert.Parameters.Add(
                            "$qmin", SqliteType.Real);
                        SqliteParameter qmax = insert.Parameters.Add(
                            "$qmax", SqliteType.Real);
                        SqliteParameter u = insert.Parameters.Add(
                            "$u", SqliteType.Real);
                        SqliteParameter? p = hasActivePower
                            ? insert.Parameters.Add("$p", SqliteType.Real)
                            : null;
                        SqliteParameter isFixed = insert.Parameters.Add(
                            "$fixed", SqliteType.Integer);

                        foreach (DeviceMode item in modes)
                        {
                            dev.Value = item.DeviceId;
                            hour.Value = item.Hour;
                            isOn.Value = item.IsOn
                                ? 1
                                : 0;
                            q.Value = ToDbValue(item.ReactivePower);
                            qmin.Value = ToDbValue(item.MinReactivePower);
                            qmax.Value = ToDbValue(item.MaxReactivePower);
                            u.Value = ToDbValue(item.SetVoltage);

                            if (p != null)
                            {
                                p.Value = ToDbValue(item.ActivePower);
                            }

                            isFixed.Value = item.IsFixed
                                ? 1
                                : 0;
                            insert.ExecuteNonQuery();
                        }
                    }

                    using (var restore = CreateCommand(connection,
                        transaction, ("INSERT OR IGNORE INTO " +
                            "Device_mode(id_dev,hour,is_on," +
                            "is_fixed,position_dev) SELECT id_dev,hour," +
                            "CASE WHEN position_dev=0 " +
                            "THEN 1 ELSE 0 END,0,position_dev " +
                            "FROM _mandatory_backup; " +
                            "DROP TABLE _mandatory_backup")))
                    {
                        restore.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }
            }
        }

        /// <inheritdoc />
        public ControlPoint SaveMainNode(
            int controlPointId,
            int nodeNumber,
            Action<ControlPoint, ControlPoint> saveLayout)
        {
            if (nodeNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeNumber));
            }

            ArgumentNullException.ThrowIfNull(saveLayout);
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            ControlPoint before = ReadControlPoint(
                connection, transaction, controlPointId);

            if (before.MainNode?.Number == nodeNumber)
            {
                return before;
            }

            using (var owner = CreateCommand(connection, transaction,
                "SELECT id_cp FROM Node WHERE id_node=$node"))
            {
                owner.Parameters.AddWithValue("$node", nodeNumber);
                object? value = owner.ExecuteScalar();

                if (value != null && Convert.ToInt32(value) != controlPointId)
                {
                    throw new VrdoException(
                        "Узел принадлежит другому объекту",
                        "Узел " + nodeNumber + "; код объекта: " + value);
                }
            }

            using (var remove = CreateCommand(connection, transaction,
                "DELETE FROM Node " +
                "WHERE id_cp=$cp AND is_main=1 AND id_node<>$node"))
            {
                remove.Parameters.AddWithValue("$cp", controlPointId);
                remove.Parameters.AddWithValue("$node", nodeNumber);
                remove.ExecuteNonQuery();
            }

            using (var insert = CreateCommand(connection, transaction,
                "INSERT INTO Node(id_node,id_cp,is_main) " +
                "VALUES($node,$cp,1) ON CONFLICT(id_node) " +
                "DO UPDATE SET is_main=1"))
            {
                insert.Parameters.AddWithValue("$node", nodeNumber);
                insert.Parameters.AddWithValue("$cp", controlPointId);
                insert.ExecuteNonQuery();
            }

            var nodes = before.Nodes
                .Where(node => !node.IsMain && node.Number != nodeNumber)
                    .Append(new ControlPointNode(nodeNumber, true));
            var after = new ControlPoint(
                before.Id, before.PowerSystemId, before.Name, nodes);
            saveLayout(before, after);
            transaction.Commit();
            return after;
        }

        /// <summary>
        /// Считывает КП и его узлы внутри транзакции смены основного узла
        /// </summary>
        /// <param name="connection">Соединение с БД.</param>
        /// <param name="transaction">Транзакция изменения узла.</param>
        /// <param name="controlPointId">Идентификатор КП.</param>
        /// <returns>Текущие данные КП из БД.</returns>
        private static ControlPoint ReadControlPoint(
            SqliteConnection connection,
            SqliteTransaction transaction,
            int controlPointId)
        {
            int systemId;
            string name;
            using (var command = CreateCommand(connection, transaction,
                "SELECT id_ps,name_cp FROM Control_point WHERE id_cp=$cp"))
            {
                command.Parameters.AddWithValue("$cp", controlPointId);
                using var reader = command.ExecuteReader();

                if (!reader.Read())
                {
                    throw new VrdoException(
                        "Объект не найден в БД", "Код объекта: " + controlPointId);
                }
                systemId = reader.GetInt32(0);
                name = reader.GetString(1);
            }

            var nodes = new List<ControlPointNode>();
            using (var command = CreateCommand(connection, transaction,
                "SELECT id_node,is_main FROM Node WHERE id_cp=$cp"))
            {
                command.Parameters.AddWithValue("$cp", controlPointId);
                using var reader = command.ExecuteReader();

                while (reader.Read())
                {
                    nodes.Add(new ControlPointNode(
                        reader.GetInt32(0), reader.GetInt32(1) == 1));
                }
            }

            return new ControlPoint(controlPointId, systemId, name, nodes);
        }

        /// <summary>
        /// Создает СКРМ по строке результата запроса.
        /// </summary>
        /// <param name="reader">Строка результата запроса
        /// справочника СКРМ</param>
        /// <returns>СКРМ или <c>null</c>, если для СКРМ
        /// не задан подтип</returns>
        private static Device? ReadDevice(SqliteDataReader reader)
        {
            DeviceType type;

            if (!DeviceNames.TryParseType(reader.GetString(1), out type))
            {
                return null;
            }

            int id = reader.GetInt32(0);
            string name = reader.GetString(2);
            switch (type)
            {
                case DeviceType.Controlled:
                {
                    return reader.IsDBNull(3)
                        ? null
                        : new Device(id, type, name, reader.GetInt32(3), null);
                }
                case DeviceType.Switched:
                {
                    SwitchedDeviceKind kind;

                    if (reader.IsDBNull(4) || !DeviceNames.TryParseKind(
                        reader.GetString(5), out kind))
                    {
                        return null;
                    }

                    return new Device(id, type, name, reader.GetInt32(4), kind);
                }
                default:
                {
                    return reader.IsDBNull(6)
                        ? null
                        : new Device(id, type, name, reader.GetInt32(6), null);
                }
            }
        }

        /// <summary>
        /// Добавляет дату графика без удаления существующих строк БД.
        /// Старые границы остаются без даты и не заменяют графики API.
        /// </summary>
        /// <param name="connection">Открытое соединение с существующей БД</param>
        private static void EnsureScheduleDateColumn(
            SqliteConnection connection)
        {
            using (SqliteCommand check = connection.CreateCommand())
            {
                check.CommandText = "PRAGMA table_info(Voltage_schedule)";
                using SqliteDataReader reader = check.ExecuteReader();

                while (reader.Read())
                {
                    if (reader.GetString(1) == "schedule_date")
                    {
                        return;
                    }
                }
            }

            using SqliteCommand alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE Voltage_schedule " +
                "ADD COLUMN schedule_date TEXT NULL";
            alter.ExecuteNonQuery();
        }

        /// <summary>
        /// Разбирает дату и время, сохраненные в БД.
        /// </summary>
        /// <param name="text">Дата и время в формате ISO 8601</param>
        /// <returns>Дата и время</returns>
        private static DateTime ParseDateTime(string text)
        {
            DateTime value;

            if (DateTime.TryParseExact(text, DateTimeFormat,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out value) ||
                DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out value))
            {
                return value;
            }
            return DateTime.MinValue;
        }

        /// <summary>
        /// Преобразует необязательное значение в значение параметра запроса.
        /// </summary>
        /// <param name="value">Значение</param>
        /// <returns>Значение или <see cref="DBNull.Value" /></returns>
        private static object ToDbValue(double? value)
        {
            return value.HasValue
                ? (object)value.Value
                : DBNull.Value;
        }

        /// <summary>
        /// Создает команду в транзакции
        /// </summary>
        /// <param name="connection">Соединение</param>
        /// <param name="transaction">Транзакция</param>
        /// <param name="sql">Текст запроса</param>
        /// <returns>Команда</returns>
        private static SqliteCommand CreateCommand(
            SqliteConnection connection, SqliteTransaction transaction, string sql)
        {
            SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command;
        }

        /// <summary>
        /// Открывает соединение с БД и включает проверку внешних ключей
        /// </summary>
        /// <returns>Открытое соединение</returns>
        private SqliteConnection OpenConnection()
        {
            SqliteConnection connection =
                new SqliteConnection(_connectionString);
            connection.Open();

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA foreign_keys = ON";
                command.ExecuteNonQuery();
            }
            return connection;
        }

        /// <summary>
        /// Проверяет наличие столбца в таблице Device_mode
        /// </summary>
        /// <param name="connection">Открытое соединение с базой SQLite</param>
        /// <param name="column">Имя проверяемого столбца Device_mode</param>
        /// <returns>True, если столбец найден без учета регистра имени</returns>
        private static bool HasColumn(SqliteConnection connection, string column)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info(Device_mode)";
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Добавляет position_dev со значением 2,
        /// если столбец еще отсутствует
        /// </summary>
        /// <param name="connection">Открытое соединение с базой SQLite</param>
        private static void EnsurePositionColumn(SqliteConnection connection)
        {
            if (!HasColumn(connection, "position_dev"))
            {
                using var command = connection.CreateCommand();
                command.CommandText = ("ALTER TABLE Device_mode " +
                    "ADD COLUMN position_dev INTEGER NOT NULL DEFAULT 2 " +
                    "CHECK(position_dev IN (0,1,2))");
                command.ExecuteNonQuery();
            }
        }

        /// <inheritdoc />
        public IReadOnlyDictionary<int, MandatoryPosition> GetMandatoryPositions()
        {
            using var connection = OpenConnection();
            EnsurePositionColumn(connection);
            using var command = connection.CreateCommand();
            command.CommandText = ("SELECT id_dev,MIN(position_dev)," +
                "MAX(position_dev) FROM Device_mode GROUP BY id_dev");
            using var reader = command.ExecuteReader();
            var result = new Dictionary<int, MandatoryPosition>();

            while (reader.Read())
            {
                int id = reader.GetInt32(0), min = reader.GetInt32(1),
                    max = reader.GetInt32(2);

                if (min < 0 || max > 2 || min != max)
                {
                    throw new VrdoException(
                        $"Некорректные обязательные положения в БД",
                        "СКРМ id= {id}: position_dev должен быть одинаковым" +
                            " во всех часах и равняться 0, 1 или 2.");
                }

                if (min != 2)
                {
                    result[id] = (MandatoryPosition)min;
                }
            }

            return result;
        }

        /// <inheritdoc />
        public void SaveMandatoryPositions(
            IReadOnlyDictionary<int, MandatoryPosition> positions)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            using var connection = OpenConnection();
            EnsurePositionColumn(connection);
            using var transaction = connection.BeginTransaction();

            foreach (var pair in positions)
            {
                if (!Enum.IsDefined(pair.Value))
                {
                    throw new ArgumentException(
                        "Недопустимое положение СКРМ");
                }

                using var check = CreateCommand(connection, transaction,
                    ("SELECT COUNT(*) FROM Device WHERE id_dev=$id " +
                    "AND type_dev IN ('Управляемые','Коммутируемые')"));
                check.Parameters.AddWithValue("$id", pair.Key);

                if (Convert.ToInt32(check.ExecuteScalar()) != 1)
                {
                    throw new VrdoException("Не удалось сохранить положения",
                        "СКРМ не найдено или имеет тип генератора: " + pair.Key);
                }
            }

            using (var clear = CreateCommand(connection, transaction,
                "UPDATE Device_mode SET position_dev=2"))
            {
                clear.ExecuteNonQuery();
            }

            using var command = CreateCommand(connection, transaction,
                ("INSERT INTO Device_mode(id_dev,hour,is_on,is_fixed,position_dev) " +
                "VALUES($dev,$hour,$on,0,$position) ON CONFLICT(id_dev,hour) " +
                "DO UPDATE SET position_dev=excluded.position_dev"));
            var dev = command.Parameters.Add("$dev", SqliteType.Integer);
            var hour = command.Parameters.Add("$hour", SqliteType.Integer);
            var on = command.Parameters.Add("$on", SqliteType.Integer);
            var position = command.Parameters.Add("$position", SqliteType.Integer);

            foreach (var pair in positions)
            {
                if (pair.Value == MandatoryPosition.Unspecified)
                {
                    continue;
                }

                for (int h = 1; h <= 24; h++)
                {
                    dev.Value = pair.Key;
                    hour.Value = h;
                    on.Value = pair.Value == MandatoryPosition.On
                        ? 1
                        : 0;
                    position.Value = (int)pair.Value;
                    command.ExecuteNonQuery();
                }
            }
            transaction.Commit();
        }
    }
}
