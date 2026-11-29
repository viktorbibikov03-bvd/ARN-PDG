using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;

namespace VrdoPdg.Infrastructure
{
    public sealed partial class ModelDataRepository
    {
        private static bool HasColumn(SqliteConnection connection, string column)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info(Device_mode)";
            using var reader = command.ExecuteReader();
            while (reader.Read()) if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void EnsurePositionColumn(SqliteConnection connection)
        {
            if (!HasColumn(connection, "position_dev"))
            {
                using var command = connection.CreateCommand();
                command.CommandText = "ALTER TABLE Device_mode ADD COLUMN position_dev INTEGER NOT NULL DEFAULT 2 CHECK(position_dev IN (0,1,2))";
                command.ExecuteNonQuery();
            }
        }

        /// <inheritdoc/>
        public IReadOnlyDictionary<int, MandatoryPosition> GetMandatoryPositions()
        {
            using var connection = OpenConnection();
            EnsurePositionColumn(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT id_dev,MIN(position_dev),MAX(position_dev) FROM Device_mode GROUP BY id_dev";
            using var reader = command.ExecuteReader();
            var result = new Dictionary<int, MandatoryPosition>();
            while (reader.Read())
            {
                int id = reader.GetInt32(0), min = reader.GetInt32(1), max = reader.GetInt32(2);
                if (min < 0 || max > 2 || min != max)
                    throw new VrdoException("Некорректные обязательные положения в БД",
                        "СКРМ id=" + id + ": position_dev должен быть одинаковым во всех часах и равняться 0, 1 или 2.");
                if (min != 2) result[id] = (MandatoryPosition)min;
            }
            return result;
        }

        /// <inheritdoc/>
        public void SaveMandatoryPositions(IReadOnlyDictionary<int, MandatoryPosition> positions)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            using var connection = OpenConnection();
            EnsurePositionColumn(connection);
            using var transaction = connection.BeginTransaction();
            foreach (var pair in positions)
            {
                if (!Enum.IsDefined(pair.Value)) throw new ArgumentException("Недопустимое положение СКРМ");
                using var check = CreateCommand(connection, transaction,
                    "SELECT COUNT(*) FROM Device WHERE id_dev=$id AND type_dev IN ('Управляемые','Коммутируемые')");
                check.Parameters.AddWithValue("$id", pair.Key);
                if (Convert.ToInt32(check.ExecuteScalar()) != 1)
                    throw new VrdoException("Не удалось сохранить положения", "СКРМ не найдено или имеет тип генератора: " + pair.Key);
            }
            using (var clear = CreateCommand(connection, transaction, "UPDATE Device_mode SET position_dev=2")) clear.ExecuteNonQuery();
            using var command = CreateCommand(connection, transaction,
                "INSERT INTO Device_mode(id_dev,hour,is_on,is_fixed,position_dev) VALUES($dev,$hour,$on,0,$position) "
                + "ON CONFLICT(id_dev,hour) DO UPDATE SET position_dev=excluded.position_dev");
            var dev = command.Parameters.Add("$dev", SqliteType.Integer);
            var hour = command.Parameters.Add("$hour", SqliteType.Integer);
            var on = command.Parameters.Add("$on", SqliteType.Integer);
            var position = command.Parameters.Add("$position", SqliteType.Integer);
            foreach (var pair in positions)
            {
                if (pair.Value == MandatoryPosition.Unspecified) continue;
                for (int h = 1; h <= 24; h++)
                {
                    dev.Value = pair.Key; hour.Value = h; on.Value = pair.Value == MandatoryPosition.On ? 1 : 0;
                    position.Value = (int)pair.Value; command.ExecuteNonQuery();
                }
            }
            transaction.Commit();
        }
    }
}
