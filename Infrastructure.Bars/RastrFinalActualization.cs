using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

using ASTRALib;

using VrdoPdg.Model;
using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>
    /// Подготовка почасовых команд и типизированный вызов IRastr.Actualize
    /// </summary>
    internal static class RastrFinalActualization
    {
        /// <summary>
        /// Порядок столбцов таблицы Param при чтении и записи команд.
        /// </summary>
        private static readonly string[] Fields =
        {
            "Type",
            "NPoint1",
            "NPoint2",
            "Ad1",
            "Ad2",
            "Ad3",
            "Value1",
            "Value2",
            "Value3",
            "Priority"
        };

        /// <summary>
        /// Подготавливает команды в памяти и актуализирует все 24 часа МТ.
        /// </summary>
        /// <param name="rastr">
        /// Открытая МТ в рабочем STA-потоке.
        /// </param>
        /// <param name="topology">
        /// Исходные команды состояния из smp_smzu.csv.
        /// </param>
        /// <param name="voltages">
        /// Задания smp_vzd.csv или null, если файл не загружен.
        /// </param>
        /// <param name="changes">
        /// Принятые воздействия ВРДО по всем часам.
        /// </param>
        /// <exception cref="VrdoException">
        /// Не найден шаблон приоритетов или Actualize завершился с ошибкой.
        /// </exception>
        internal static void Run(IRastr rastr, SmpSmzuDocument topology,
            SmpSmzuDocument? voltages, IReadOnlyList<SmpSmzuRecord> changes)
        {
            using var diagnostics = new RastrActualizationDiagnostics(rastr);
            using (var scope = new ComScope())
            {
                var tables = scope.Keep(rastr.Tables);
                ConfigureActualization(tables, scope);
                var parameters = scope.Keep((ITable)tables.Item("Param"));
                var columns = scope.Keep(parameters.Cols);
                if (columns.Find["Priority"] < 0)
                {
                    throw new VrdoException(
                        "Не найдена колонка Param.Priority",
                        ("Для актуализации требуется шаблон МТ с "
                        + "поддержкой приоритетов смены параметров."));
                }

                var fields = Fields.Select(name =>
                    scope.Keep((ICol)columns.Item(name))).ToArray();
                int lockEvent = rastr.LockEvent;
                rastr.LockEvent = 1;
                try
                {
                    parameters.SetSel(string.Empty);
                    Import(parameters, fields, topology);
                    if (voltages != null)
                    {
                        Import(parameters, fields, voltages);
                    }

                    foreach (SmpSmzuRecord change in changes)
                    {
                        Overlay(parameters, fields, change);
                    }
                }
                finally
                {
                    rastr.LockEvent = lockEvent;
                }

                rastr.SquashApplyParameters();
                var normalized = scope.Keep((ITable)tables.Item("Param"));
                var normalizedColumns = scope.Keep(normalized.Cols);
                normalized.SetSel("Type=16");
                scope.Keep((ICol)normalizedColumns.Item("Value1")).Calc(
                    "Value2");
                scope.Keep((ICol)normalizedColumns.Item("Value2")).Calc("0");
                scope.Keep((ICol)normalizedColumns.Item("Value3")).Calc("0");
                scope.Keep((ICol)normalizedColumns.Item("Type")).Calc("21");
                normalized.SetSel(string.Empty);
                RastrRetCode code = rastr.Actualize(1, 24, 0, 0);
                if (code != RastrRetCode.AST_OK)
                {
                    throw diagnostics.Failure(code);
                }
            }
        }

        /// <summary>
        /// Задает параметры расчета генерации и актуализации по базовому
        /// режиму.
        /// </summary>
        /// <param name="tables">
        /// Таблицы текущей МТ Rastr.
        /// </param>
        /// <param name="scope">
        /// Область владения временными COM-ссылками.
        /// </param>
        private static void ConfigureActualization(Tables tables,
            ComScope scope)
        {
            var regim = scope.Keep((ITable)tables.Item("com_regim"));
            var regimColumns = scope.Keep(regim.Cols);
            if (regim.Size == 0)
            {
                regim.AddRow();
            }

            scope.Keep((ICol)regimColumns.Item("gen_p")).set_Z(0, 1);
            var actualize = scope.Keep((ITable)tables.Item("com_actualize"));
            var columns = scope.Keep(actualize.Cols);
            if (actualize.Size == 0)
            {
                actualize.AddRow();
            }

            if (columns.Find["ExternalBase"] < 0)
            {
                scope.Keep(columns.Add("ExternalBase", PropTT.PR_BOOL));
            }

            scope.Keep((ICol)columns.Item("ExternalBase")).set_Z(0, 1);
            scope.Keep((ICol)columns.Item("ForecastItCount")).set_Z(0, 3);
            scope.Keep((ICol)columns.Item("CheckPgLimits")).set_Z(0, 0);
        }

        /// <summary>
        /// Накладывает команды документа, сохраняя их исходные приоритеты.
        /// </summary>
        /// <param name="parameters">
        /// Таблица почасовых смен параметров Param.
        /// </param>
        /// <param name="fields">
        /// Столбцы Param в порядке массива Fields.
        /// </param>
        /// <param name="document">
        /// Содержимое импортируемого файла CSV.
        /// </param>
        private static void Import(ITable parameters, ICol[] fields,
            SmpSmzuDocument document)
        {
            foreach (SmpSmzuRecord record in document.Records)
            {
                int priority = 0;
                if (record.LineNumber > 0 && record.LineNumber <= document.
                    Lines.Count)
                {
                    string[] original = document.Lines[record.LineNumber - 1].
                        Split(';');
                    if (original.Length == 10
                        && !string.IsNullOrWhiteSpace(original[9]))
                    {
                        priority = int.Parse(original[9].Trim(),
                            CultureInfo.InvariantCulture);
                    }
                }

                Overlay(parameters, fields, record, priority, true);
            }
        }

        /// <summary>
        /// Преобразует команду CSV в значения столбцов Param.
        /// </summary>
        /// <param name="record">
        /// Команда смены параметров за диапазон часов.
        /// </param>
        /// <returns>
        /// Тип, часы, адрес, значения и исходный нулевой приоритет.
        /// </returns>
        private static object? [] Values(SmpSmzuRecord record)
        {
            return new object? []
            {
                record.TypeCode,
                record.StartHour,
                record.EndHour,
                record.Address1,
                record.Address2,
                record.Address3,
                record.Value1,
                record.Value2,
                record.Value3,
                0
            };
        }

        /// <summary>
        /// Заменяет пересекающиеся команды того же объекта и сохраняет
        /// оставшиеся часы.
        /// </summary>
        /// <param name="table">
        /// Таблица Param, в которую вносятся команды.
        /// </param>
        /// <param name="fields">
        /// Столбцы Param в порядке массива Fields.
        /// </param>
        /// <param name="change">
        /// Новая команда для указанного объекта и часов.
        /// </param>
        /// <param name="priority">
        /// Приоритет добавляемой команды.
        /// </param>
        /// <param name="samePriorityOnly">
        /// Заменять пересечения только с тем же приоритетом.
        /// </param>
        private static void Overlay(ITable table, ICol[] fields,
            SmpSmzuRecord change, int priority = 0,
            bool samePriorityOnly = false)
        {
            for (int row = table.Size - 1; row >= 0; row--)
            {
                if (Integer(fields[0], row) != change.TypeCode
                    || Integer(fields[3], row) != change.Address1
                    || Integer(fields[4], row) != change.Address2
                    || Integer(fields[5], row) != change.Address3)
                {
                    continue;
                }

                if (samePriorityOnly && Integer(fields[9], row) != priority)
                {
                    continue;
                }

                int start = Integer(fields[1], row);
                int end = Integer(fields[2], row);
                if (start > change.EndHour || end < change.StartHour)
                {
                    continue;
                }

                bool left = start < change.StartHour;
                bool right = end > change.EndHour;
                if (left && right)
                {
                    object? [] copy = fields.Select(field =>
                        field.get_Z(row)).ToArray();
                    copy[1] = change.EndHour + 1;
                    Add(table, fields, copy);
                    fields[2].set_Z(row, change.StartHour - 1);
                }
                else if (left)
                {
                    fields[2].set_Z(row, change.StartHour - 1);
                }
                else if (right)
                {
                    fields[1].set_Z(row, change.EndHour + 1);
                }
                else
                {
                    table.DelRow(row);
                }
            }

            object? [] values = Values(change);
            values[9] = priority;
            Add(table, fields, values);
        }

        /// <summary>
        /// Читает целое значение столбца, заменяя отсутствующее значение
        /// нулем.
        /// </summary>
        /// <param name="field">
        /// Столбец, из которого читается значение.
        /// </param>
        /// <param name="row">
        /// Индекс строки таблицы Param, начиная с нуля.
        /// </param>
        /// <returns>
        /// Целое значение ячейки или ноль для пустой ячейки.
        /// </returns>
        private static int Integer(ICol field, int row)
        {
            object? value = field.get_Z(row);
            return value == null || value is DBNull ? 0
                : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Добавляет в Param строку с заданными значениями столбцов.
        /// </summary>
        /// <param name="table">
        /// Таблица Param, в которую вносятся команды.
        /// </param>
        /// <param name="fields">
        /// Столбцы Param в порядке массива Fields.
        /// </param>
        /// <param name="values">
        /// Значения новой строки в порядке массива Fields.
        /// </param>
        private static void Add(ITable table, ICol[] fields,
            object? [] values)
        {
            int row = table.Size;
            table.AddRow();
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i].set_Z(row, values[i] ?? string.Empty);
            }
        }

        /// <summary>
        /// Владеет временными COM-ссылками и освобождает их в обратном
        /// порядке.
        /// </summary>
        private sealed class ComScope : IDisposable
        {
            /// <summary>
            /// COM-ссылки, освобождаемые при завершении области
            /// использования.
            /// </summary>
            private readonly List<object> _references = new List<object>();

            /// <summary>
            /// Регистрирует COM-ссылку для последующего освобождения.
            /// </summary>
            /// <typeparam name="T">
            /// Тип сохраняемой ссылки.
            /// </typeparam>
            /// <param name="value">
            /// Полученная от Rastr COM-ссылка или обычный объект.
            /// </param>
            /// <returns>
            /// Переданный объект без изменения его состояния.
            /// </returns>
            internal T Keep<T>(T value)
                where T : class
            {
                if (Marshal.IsComObject(value))
                {
                    _references.Add(value);
                }

                return value;
            }

            /// <summary>
            /// Освобождает зарегистрированные COM-ссылки в обратном порядке.
            /// </summary>
            public void Dispose()
            {
                if (OperatingSystem.IsWindows())
                {
                    for (int i = _references.Count - 1; i >= 0; i--)
                    {
                        Marshal.ReleaseComObject(_references[i]);
                    }
                }
            }
        }
    }
}
