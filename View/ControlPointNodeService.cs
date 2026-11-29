using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Storage;
using VrdoPdg.View.Layout;

namespace VrdoPdg.View
{
    /// <summary>
    /// Согласованное сохранение основного узла в БД и схеме таблиц JSON.
    /// Каталоги, резервные копии и диагностические файлы не создаются.
    /// </summary>
    internal sealed class ControlPointNodeService
    {
        /// <summary>Репозиторий справочников системы.</summary>
        private readonly IModelDataRepository _repository;

        /// <summary>Транзакционный интерфейс смены основного узла.</summary>
        private readonly IControlPointNodeRepository _nodes;

        /// <summary>Путь к действующему файлу схемы таблиц.</summary>
        private readonly string _path;

        /// <summary>Протокол сообщений интерфейса.</summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>Создает сервис сохранения узла КП.</summary>
        /// <param name="repository">
        /// Репозиторий с поддержкой смены узла.
        /// </param>
        /// <param name="path">
        /// Путь к существующему hourly-layout.json.
        /// </param>
        /// <param name="protocol">Протокол текущего сеанса.</param>
        public ControlPointNodeService(
            IModelDataRepository repository,
            string path,
            CalculationProtocol protocol)
        {
            _repository = repository
                ?? throw new ArgumentNullException(nameof(repository));
            _nodes = repository as IControlPointNodeRepository
                ?? throw new ArgumentException(
                    "Репозиторий не поддерживает смену узла КП");
            _path = path;
            _protocol = protocol
                ?? throw new ArgumentNullException(nameof(protocol));
        }

        /// <summary>
        /// Сохраняет новый узел. При сбое JSON отменяется транзакция БД,
        /// при сбое фиксации БД восстанавливаются прежние байты JSON.
        /// </summary>
        /// <param name="controlPointId">Идентификатор выбранного КП.</param>
        /// <param name="nodeNumber">Новый положительный номер узла.</param>
        /// <param name="catalog">
        /// Каталог МТ или null, если МТ не открыта.
        /// </param>
        /// <returns>Обновленные данные КП и схема таблиц.</returns>
        public (ControlPoint Point, HourlyLayout Layout) Save(
            int controlPointId,
            int nodeNumber,
            MegapointCatalog? catalog)
        {
            if (nodeNumber <= 0)
            {
                throw new VrdoException(
                    "Некорректный номер узла",
                    "Введите целое число больше 0");
            }

            if (catalog != null && catalog.GetNodeName(nodeNumber) == null)
            {
                throw new VrdoException(
                    "Узел отсутствует в загруженной МТ",
                    "Номер узла: " + nodeNumber);
            }

            var systems = _repository.GetPowerSystems()
                .ToDictionary(system => system.Id, system => system.Name);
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

            HourlyLayout layout = HourlyLayout.Parse(text);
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
            ControlPoint point;
            try
            {
                point = _nodes.SaveMainNode(
                    controlPointId, nodeNumber, (before, after) =>
                    {
                        UpdateDocument(document, before, after, systems);
                        string json = document.ToJsonString(options);
                        layout = HourlyLayout.Parse(json);
                        string newline =
                            text.Contains("\r\n") ? "\r\n" : "\n";
                        json = json.Replace("\n", newline) + newline;
                        byte[] bytes = encoding.GetBytes(json);
                        byte[] preamble = encoding.GetPreamble();
                        if (preamble.Length > 0
                            && original.AsSpan().StartsWith(preamble))
                        {
                            bytes = preamble.Concat(bytes).ToArray();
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
                            updateError.Message + Environment.NewLine
                            + restoreError.Message, updateError);
                    }
                }

                throw;
            }

            _protocol.Add(
                ProtocolTag.Info,
                "Основной узел КП сохранен",
                point.Name + "; узел " + nodeNumber);
            return (point, layout);
        }

        /// <summary>
        /// Перезаписывает открытый файл без создания каталогов.
        /// </summary>
        /// <param name="stream">Открытый файл схемы с правом записи.</param>
        /// <param name="bytes">Полное содержимое файла.</param>
        private static void WriteBytes(FileStream stream, byte[] bytes)
        {
            stream.Position = 0;
            stream.Write(bytes);
            stream.SetLength(bytes.LongLength);
            stream.Flush(true);
        }

        /// <summary>
        /// Обновляет только столбцы напряжения выбранного КП. Сначала
        /// используется имя КП, затем его старый узел для имен-псевдонимов.
        /// </summary>
        /// <param name="document">Редактируемое дерево JSON.</param>
        /// <param name="before">Данные КП до смены узла.</param>
        /// <param name="after">Данные КП после смены узла.</param>
        /// <param name="systems">
        /// Имена энергосистем по идентификаторам.
        /// </param>
        private static void UpdateDocument(
            JsonObject document,
            ControlPoint before,
            ControlPoint after,
            IReadOnlyDictionary<int, string> systems)
        {
            var powerSystems = document["powerSystems"]!.AsArray();
            var points = powerSystems.OfType<JsonObject>()
                .SelectMany(system => system["blocks"]!.AsArray())
                .OfType<JsonObject>()
                .SelectMany(block => block["controlPoints"]!.AsArray())
                .OfType<JsonObject>().ToList();
            var matches = points.Where(point => string.Equals(
                point["name"]!.GetValue<string>().Trim(), before.Name.Trim(),
                StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0 && before.MainNode != null)
            {
                matches = points.Where(point => Columns(point).Any(item =>
                    item.Column["number"]!.GetValue<int>()
                        == before.MainNode.Number)).ToList();
            }

            if (matches.Count > 1)
            {
                throw new VrdoException(
                    "КП неоднозначно задан в hourly-layout.json",
                    before.Name);
            }

            JsonObject target;
            if (matches.Count == 0)
            {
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
                        ["name"] = name, ["blocks"] = new JsonArray()
                    };
                    powerSystems.Add(system);
                }

                target = new JsonObject
                {
                    ["name"] = after.Name, ["groups"] = new JsonArray()
                };
                system["blocks"]!.AsArray().Add(new JsonObject
                {
                    ["controlPoints"] = new JsonArray(target)
                });
            }
            else
            {
                target = matches[0];
            }

            int number = after.MainNode!.Number;
            var columns = Columns(target).ToList();
            foreach (var item in columns.Where(item =>
                item.Column["number"]!.GetValue<int>()
                    == before.MainNode?.Number))
            {
                bool duplicate = Columns(target).Any(other =>
                    !ReferenceEquals(other.Column, item.Column)
                    && Kind(other.Column) == Kind(item.Column)
                    && other.Column["number"]!.GetValue<int>() == number);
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
                        ["caption"] = "U сш", ["columns"] = new JsonArray()
                    };
                    groups.Insert(0, group);
                }

                group["columns"]!.AsArray().Add(new JsonObject
                {
                    ["kind"] = "BusVoltage", ["number"] = number
                });
            }
        }

        /// <summary>
        /// Возвращает столбцы напряжения, относящиеся к КП.
        /// </summary>
        /// <param name="point">Объект КП в дереве JSON.</param>
        /// <returns>Массив-владелец и каждый столбец напряжения КП.</returns>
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
                    if (kind == HourlyLayoutColumnKind.BusVoltage
                        || (voltageGroup
                            && (kind == HourlyLayoutColumnKind.SetVoltage
                                || kind ==
                                    HourlyLayoutColumnKind.GeneratorVoltage)))
                    {
                        yield return (columns, column);
                    }
                }
            }
        }

        /// <summary>Читает строковый или числовой вид столбца JSON.</summary>
        /// <param name="column">Столбец схемы таблицы.</param>
        /// <returns>Вид отображаемого значения.</returns>
        private static HourlyLayoutColumnKind Kind(JsonObject column)
        {
            var value = column["kind"]!.AsValue();
            return value.TryGetValue<string>(out var name)
                ? Enum.Parse<HourlyLayoutColumnKind>(name, true)
                : (HourlyLayoutColumnKind)value.GetValue<int>();
        }
    }
}
