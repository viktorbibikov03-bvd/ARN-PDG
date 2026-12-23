using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Хранение hourly-layout.json с сохранением кодировки и восстановлением
    /// файла при ошибке согласованного изменения узла в БД
    /// </summary>
    /// <remarks>
    /// Создает хранилище схемы
    /// </remarks>
    /// <param name="path">Путь к hourly-layout.json</param>
    public sealed class HourlyLayoutStorage(string path) : IHourlyLayoutStorage
    {
        /// <summary>
        /// Путь к существующей схеме таблиц
        /// </summary>
        private readonly string _path = path;

        /// <summary>
        /// Читает содержимое схемы из существующего файла
        /// </summary>
        /// <returns>Текст схемы таблиц</returns>
        public string Read()
        {
            try
            {
                return File.ReadAllText(_path);
            }
            catch (Exception exception) when (exception is IOException ||
                exception is UnauthorizedAccessException)
            {
                throw new InvalidDataException(exception.Message, exception);
            }
        }

        /// <inheritdoc />
        public ControlPoint UpdateMainNode(
            IReadOnlyDictionary<int, string> systems,
            Func<Action<ControlPoint, ControlPoint>, ControlPoint> updateNode,
            Action<string> validateLayout)
        {
            ArgumentNullException.ThrowIfNull(systems);
            ArgumentNullException.ThrowIfNull(updateNode);
            ArgumentNullException.ThrowIfNull(validateLayout);
            using var stream = new FileStream(
                _path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            var original = new byte[checked((int)stream.Length)];
            stream.ReadExactly(original);
            stream.Position = 0;
            string text;
            Encoding encoding;

            using (var reader = new StreamReader(
                stream, Encoding.UTF8, true, 1024, true))
            {
                text = reader.ReadToEnd();
                encoding = reader.CurrentEncoding;
            }

            validateLayout(text);
            var document = JsonNode.Parse(
                text,
                new JsonNodeOptions { PropertyNameCaseInsensitive = true },
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                })!.AsObject();
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            bool written = false;

            try
            {
                return updateNode((before, after) =>
                {
                    UpdateDocument(document, before, after, systems);
                    string json = document.ToJsonString(options);
                    validateLayout(json);
                    string newline = text.Contains("\r\n",
                        StringComparison.Ordinal) ? "\r\n" : "\n";

                    json = json.Replace("\r\n", "\n", StringComparison.Ordinal).Replace(
                        "\n", newline, StringComparison.Ordinal) + newline;

                    byte[] bytes = encoding.GetBytes(json);
                    byte[] preamble = encoding.GetPreamble();

                    if (preamble.Length > 0 &&
                        original.AsSpan().StartsWith(preamble))
                    {
                        bytes = [.. preamble, .. bytes];
                    }

                    written = true;
                    WriteBytes(stream, bytes);
                });
            }
            catch (Exception updateError)
            {
                if (written)
                {
                    try
                    {
                        WriteBytes(stream, original);
                    }
                    catch (Exception restoreError)
                    {
                        throw new VrdoException(
                            "Не удалось восстановить схему таблицы",
                            updateError.Message + Environment.NewLine +
                            restoreError.Message, updateError);
                    }
                }

                throw;
            }
        }

        /// <summary>
        /// Перезаписывает открытый файл без создания каталогов
        /// </summary>
        /// <param name="stream">Открытый файл схемы с правом записи</param>
        /// <param name="bytes">Полное содержимое файла</param>
        private static void WriteBytes(FileStream stream, byte[] bytes)
        {
            stream.Position = 0;
            stream.Write(bytes);
            stream.SetLength(bytes.LongLength);
            stream.Flush(true);
        }

        /// <summary>
        /// Обновляет только столбцы напряжения выбранного КП. Сначала
        /// используется имя КП, затем его старый узел для имен-псевдонимов
        /// </summary>
        /// <param name="document">Редактируемое дерево JSON</param>
        /// <param name="before">Данные КП до смены узла</param>
        /// <param name="after">Данные КП после смены узла</param>
        /// <param name="systems">Имена энергосистем
        /// по идентификаторам</param>
        private static void UpdateDocument(JsonObject document,
            ControlPoint before, ControlPoint after,
            IReadOnlyDictionary<int, string> systems)
        {
            var powerSystems = document["powerSystems"]!.AsArray();
            JsonObject target = FindLayoutPoint(powerSystems, before)
                ?? CreateLayoutPoint(powerSystems, after, systems);
            UpdateVoltageColumns(target, before, after.MainNode!.Number);
        }

        /// <summary>
        /// Ищет КП по имени, затем по старому основному узлу;
        /// неоднозначность запрещена
        /// </summary>
        private static JsonObject? FindLayoutPoint(JsonArray powerSystems,
            ControlPoint before)
        {
            var points = powerSystems.OfType<JsonObject>()
                .SelectMany(system => system["blocks"]!.AsArray())
                    .OfType<JsonObject>().SelectMany(
                        block => block["controlPoints"]!.AsArray())
                            .OfType<JsonObject>().ToList();

            var matches = points.Where(point => string.Equals(
                point["name"]!.GetValue<string>().Trim(), before.Name.Trim(),
                StringComparison.OrdinalIgnoreCase)).ToList();

            if (matches.Count == 0 && before.MainNode != null)
            {
                matches = [.. points.Where(point => Columns(point).Any(item =>
                    item.Column["number"]!.GetValue<int>()
                        == before.MainNode.Number))];
            }

            if (matches.Count > 1)
            {
                throw new VrdoException(
                    "КП неоднозначно задан в hourly-layout.json",
                    before.Name);
            }

            return matches.Count == 0 ? null : matches[0];
        }

        /// <summary>
        /// Добавляет отсутствующий КП в существующую либо новую энергосистему
        /// </summary>
        private static JsonObject CreateLayoutPoint(JsonArray powerSystems,
            ControlPoint after, IReadOnlyDictionary<int, string> systems)
        {
            JsonObject target;
            if (!systems.TryGetValue(after.PowerSystemId, out var name))
            {
                throw new VrdoException(
                    "Энергосистема КП не найдена", after.Name);
            }

            var system = powerSystems.OfType<JsonObject>()
                .FirstOrDefault(item => string.Equals(
                    item["name"]!.GetValue<string>(), name,
                    StringComparison.OrdinalIgnoreCase));

            if (system == null)
            {
                system = new JsonObject
                {
                    ["name"] = name,
                    ["blocks"] = new JsonArray()
                };
                powerSystems.Add(system);
            }

            target = new JsonObject
            {
                ["name"] = after.Name,
                ["groups"] = new JsonArray()
            };
            system["blocks"]!.AsArray().Add(new JsonObject
            {
                ["controlPoints"] = new JsonArray(target)
            });
            return target;
        }

        /// <summary>
        /// Меняет столбцы старого узла без дублирования столбцов нового узла
        /// </summary>
        [SuppressMessage("Performance", "CA1867",
            Justification = "Поиск префикса U должен учитывать строчную " +
                "u; StartsWith(char) не сохраняет " +
                "OrdinalIgnoreCase.")]
        private static void UpdateVoltageColumns(JsonObject target,
            ControlPoint before, int number)
        {
            var columns = Columns(target).ToList();

            foreach (var item in columns.Where(item =>
                item.Column["number"]!.GetValue<int>()
                    == before.MainNode?.Number))
            {
                bool duplicate = Columns(target).Any(other =>
                    !ReferenceEquals(other.Column, item.Column) &&
                    Kind(other.Column) == Kind(item.Column) &&
                    other.Column["number"]!.GetValue<int>() == number);

                if (duplicate)
                {
                    item.Columns.Remove(item.Column);
                }
                else
                {
                    item.Column["number"] = number;
                }
            }

            if (!Columns(target).Any(item =>
                item.Column["number"]!.GetValue<int>() == number))
            {
                var groups = target["groups"]!.AsArray();

                var group = groups.OfType<JsonObject>().FirstOrDefault(item =>
                    item["caption"]!.GetValue<string>().StartsWith(
                        "U", StringComparison.OrdinalIgnoreCase));

                if (group == null)
                {
                    group = new JsonObject
                    {
                        ["caption"] = "U сш",
                        ["columns"] = new JsonArray()
                    };
                    groups.Insert(0, group);
                }

                group["columns"]!.AsArray().Add(new JsonObject
                {
                    ["kind"] = "BusVoltage",
                    ["number"] = number
                });
            }
        }

        /// <summary>
        /// Возвращает столбцы напряжения, относящиеся к КП
        /// </summary>
        /// <param name="point">Объект КП в дереве JSON</param>
        /// <returns>Массив-владелец и каждый столбец напряжения КП</returns>
        [SuppressMessage("Performance", "CA1867",
            Justification = "Поиск префикса U должен учитывать строчную " +
                "u; StartsWith(char) не сохраняет " +
                "OrdinalIgnoreCase.")]
        private static IEnumerable<(JsonArray Columns, JsonObject Column)>
            Columns(JsonObject point)
        {
            foreach (var group in point["groups"]!.AsArray()
                .OfType<JsonObject>())
            {
                var columns = group["columns"]!.AsArray();
                bool voltageGroup = group["caption"]!.GetValue<string>()
                    .StartsWith("U", StringComparison.OrdinalIgnoreCase);

                foreach (var column in columns.OfType<JsonObject>())
                {
                    var kind = Kind(column);

                    if (kind == HourlyLayoutColumnKind.BusVoltage ||
                        (voltageGroup &&
                        (kind == HourlyLayoutColumnKind.SetVoltage || kind ==
                            HourlyLayoutColumnKind.GeneratorVoltage)))
                    {
                        yield return (columns, column);
                    }
                }
            }
        }

        /// <summary>
        /// Читает строковый или числовой вид столбца JSON
        /// </summary>
        /// <param name="column">Столбец схемы таблицы</param>
        /// <returns>Вид отображаемого значения</returns>
        private static HourlyLayoutColumnKind Kind(JsonObject column)
        {
            var value = column["kind"]!.AsValue();

            return value.TryGetValue<string>(out var name)
                ? Enum.Parse<HourlyLayoutColumnKind>(name, true)
                : (HourlyLayoutColumnKind)value.GetValue<int>();
        }
    }
}
