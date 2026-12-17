using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Схема таблиц форм «Напряжение по часам» и «Сравнение расчетов»:
    /// энергосистемы, блоки КП, разделы и столбцы в том порядке, в котором
    /// они расположены на листах «U-500» файла «Анализ.xlsx»
    /// </summary>
    internal sealed class HourlyLayout
    {
        /// <summary>
        /// Нижняя граница напряжений, выделяемых цветом, по умолчанию, кВ
        /// </summary>
        public const double DefaultHighlightMinVoltage = 400;

        /// <summary>
        /// Верхняя граница напряжений, выделяемых цветом, по умолчанию, кВ
        /// </summary>
        public const double DefaultHighlightMaxVoltage = 600;

        /// <summary>
        /// Создает схему таблиц
        /// </summary>
        /// <param name="lowerVoltageBound">Нижняя граница напряжения
        /// на шинах, кВ</param>
        /// <param name="upperVoltageBound">Верхняя граница напряжения
        /// на шинах, кВ</param>
        /// <param name="powerSystems">Энергосистемы</param>
        /// <param name="highlightMinVoltage">Нижняя граница напряжений,
        /// выделяемых цветом, кВ</param>
        /// <param name="highlightMaxVoltage">Верхняя граница напряжений,
        /// выделяемых цветом, кВ</param>
        public HourlyLayout(double lowerVoltageBound,
            double upperVoltageBound,
            IReadOnlyList<HourlyLayoutPowerSystem> powerSystems,
            double highlightMinVoltage = DefaultHighlightMinVoltage,
            double highlightMaxVoltage = DefaultHighlightMaxVoltage)
        {
            LowerVoltageBound = lowerVoltageBound;
            UpperVoltageBound = upperVoltageBound;
            PowerSystems = powerSystems;
            HighlightMinVoltage = highlightMinVoltage;
            HighlightMaxVoltage = highlightMaxVoltage;
        }

        /// <summary>
        /// Пустая схема: таблицы не содержат объектов
        /// </summary>
        public static HourlyLayout Empty { get; } = new HourlyLayout(500, 525,
            new HourlyLayoutPowerSystem[0]);

        /// <summary>
        /// Нижняя граница напряжения на шинах КП, не заданных в БД, кВ
        /// </summary>
        public double LowerVoltageBound { get; }

        /// <summary>
        /// Верхняя граница напряжения на шинах КП, не заданных в БД, кВ
        /// </summary>
        public double UpperVoltageBound { get; }

        /// <summary>
        /// Энергосистемы
        /// </summary>
        public IReadOnlyList<HourlyLayoutPowerSystem> PowerSystems { get; }

        /// <summary>
        /// Нижняя граница напряжений, выделяемых цветом при выходе за границы
        /// графика, кВ: узлы другого класса напряжения не выделяются
        /// </summary>
        public double HighlightMinVoltage { get; }

        /// <summary>
        /// Верхняя граница напряжений, выделяемых цветом при выходе за
        /// границы графика, кВ
        /// </summary>
        public double HighlightMaxVoltage { get; }

        /// <summary>
        /// Загружает и проверяет схему таблиц из существующего файла
        /// </summary>
        /// <param name="path">Путь к hourly-layout.json</param>
        /// <returns>Проверенная схема таблиц</returns>
        public static HourlyLayout Load(string path)
        {
            try
            {
                return Parse(File.ReadAllText(path));
            }
            catch (Exception exception) when (exception is IOException ||
                exception is UnauthorizedAccessException)
            {
                throw new InvalidDataException(exception.Message, exception);
            }
        }

        /// <summary>
        /// Разбирает и проверяет схему таблиц в тексте JSON
        /// </summary>
        /// <param name="json">Текст схемы таблиц hourly-layout.json</param>
        /// <returns>Схема таблиц</returns>
        /// <exception cref="InvalidDataException">Текст JSON не содержит
        /// корректной схемы таблиц</exception>
        public static HourlyLayout Parse(string json)
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                RespectNullableAnnotations = true,
                RespectRequiredConstructorParameters = true
            };
            options.Converters.Add(new JsonStringEnumConverter());
            HourlyLayout? layout;

            try
            {
                JsonNode? document = JsonNode.Parse(json,
                    new JsonNodeOptions
                    {
                        PropertyNameCaseInsensitive = true
                    },
                    new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                ReadBlocks(document);
                layout = document?.Deserialize<HourlyLayout>(options);
            }
            catch (Exception exception) when (exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException)
            {
                throw new InvalidDataException(exception.Message, exception);
            }

            if (layout == null)
            {
                throw new InvalidDataException("Файл не содержит схемы таблиц");
            }

            if (layout.LowerVoltageBound >= layout.UpperVoltageBound)
            {
                throw new InvalidDataException(
                    "Нижняя граница напряжения должна быть меньше верхней");
            }

            if (layout.HighlightMinVoltage >= layout.HighlightMaxVoltage)
            {
                throw new InvalidDataException((
                    "Нижняя граница напряжений, выделяемых цветом, " +
                    "должна быть меньше верхней"));
            }

            foreach (HourlyLayoutControlPoint controlPoint in layout.
                PowerSystems.SelectMany(powerSystem =>
                powerSystem.Blocks).SelectMany(block => block))
            {
                CheckControlPointBounds(controlPoint);
            }

            return layout;
        }

        /// <summary>
        /// Преобразует прежние объекты blocks/controlPoints в списки КП.
        /// Исходный JSON не изменяется: правка выполняется в дереве памяти
        /// только перед десериализацией схемы
        /// </summary>
        /// <param name="document">Дерево исходного JSON</param>
        private static void ReadBlocks(JsonNode? document)
        {
            if (document is not JsonObject root ||
                root["powerSystems"] is not JsonArray systems)
            {
                return;
            }

            foreach (JsonNode? item in systems)
            {
                if (item is not JsonObject system ||
                    system["blocks"] is not JsonArray blocks)
                {
                    continue;
                }

                for (int index = 0; index < blocks.Count; index++)
                {
                    if (blocks[index] is not JsonObject block ||
                        block["controlPoints"] is not JsonArray points)
                    {
                        throw new JsonException(
                            "Блок схемы должен содержать массив " +
                            "controlPoints");
                    }

                    blocks[index] = points.DeepClone();
                }
            }
        }

        /// <summary>
        /// Проверяет, выделяется ли напряжение КП цветом при выходе за
        /// границы графика. Для КП со своими границами выделяются все
        /// напряжения: границы заданы для его класса напряжения. Для
        /// остальных КП выделяются только напряжения в диапазоне от
        /// <see cref="HighlightMinVoltage" /> до
        /// <see cref="HighlightMaxVoltage" />
        /// </summary>
        /// <param name="controlPoint">КП схемы таблиц</param>
        /// <param name="voltage">Напряжение, кВ</param>
        /// <returns><c>true</c>, если напряжение выделяется цветом</returns>
        public bool IsHighlighted(HourlyLayoutControlPoint controlPoint,
            double voltage)
        {
            return controlPoint.HasOwnBounds ||
                (voltage >= HighlightMinVoltage &&
                voltage <= HighlightMaxVoltage);
        }

        /// <summary>
        /// Проверяет границы напряжения КП: задаются обе границы, нижняя
        /// меньше верхней
        /// </summary>
        /// <param name="controlPoint">КП схемы таблиц</param>
        /// <exception cref="InvalidDataException">Границы КП
        /// заданы неправильно</exception>
        private static void CheckControlPointBounds(
            HourlyLayoutControlPoint controlPoint)
        {
            if (controlPoint.LowerVoltageBound.HasValue != controlPoint.
                UpperVoltageBound.HasValue)
            {
                throw new InvalidDataException("Объект «" + controlPoint.Name +
                    "»: должны быть заданы обе границы напряжения");
            }

            if (controlPoint.HasOwnBounds && controlPoint.LowerVoltageBound >=
                controlPoint.UpperVoltageBound)
            {
                throw new InvalidDataException("Объект «" + controlPoint.Name +
                    ("»: нижняя граница напряжения должна быть " +
                    "меньше верхней"));
            }
        }

        /// <summary>
        /// Возвращает объекты МТ, значения которых нужны для таблиц: узлы и
        /// реакторы всех столбцов
        /// </summary>
        /// <returns>Наблюдаемые объекты</returns>
        public ObservedObjects GetObservedObjects()
        {
            List<HourlyLayoutColumn> columns =
                PowerSystems.SelectMany(powerSystem =>
                powerSystem.Blocks).SelectMany(block =>
                block).SelectMany(controlPoint =>
                controlPoint.Groups).SelectMany(group =>
                group.Columns).ToList();

            return new ObservedObjects(columns.Where(column =>
                !column.IsReactor).Select(column => column.Number),
                columns.Where(column => column.IsReactor).Select(column =>
                column.Number));
        }
    }
}
