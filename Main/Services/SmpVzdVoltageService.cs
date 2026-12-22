using System;
using VrdoPdg.Model.SmpSmzu;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Сохраняет принятое задание генератора через файловый адаптер и
    /// обновляет документ сеанса только после успешной записи
    /// </summary>
    /// <remarks>Создает сервис сохранения заданий</remarks>
    /// <param name="writer">Модуль работы с CSV</param>
    internal sealed class SmpVzdVoltageService(ISmpVzdCsvWriter writer)
    {
        /// <summary>
        /// Модуль сохранения заданий напряжения
        /// </summary>
        private readonly ISmpVzdCsvWriter _writer = writer
            ?? throw new ArgumentNullException(nameof(writer));

        /// <summary>
        /// Сохраняет принятое задание узла в указанном часе
        /// </summary>
        /// <param name="session">Исходные данные сеанса</param>
        /// <param name="nodeNumber">Узел генератора</param>
        /// <param name="hour">Час действия задания</param>
        /// <param name="voltage">Принятое напряжение, кВ</param>
        /// <returns>Признак изменения документа</returns>
        public bool Save(SessionData session, int nodeNumber,
            int hour, double voltage)
        {
            SmpSmzuDocument? source = session.SmpVzdDocument;

            if (source == null ||
                !session.IsSmpVzdNodeFixed(nodeNumber, hour))
            {
                return false;
            }

            SmpSmzuDocument document = _writer.WriteVoltage(
                session.SmpVzdPath ?? string.Empty, source,
                nodeNumber, hour, voltage);
            if (ReferenceEquals(source, document))
            {
                return false;
            }

            session.SmpVzdDocument = document;
            return true;
        }
    }
}
