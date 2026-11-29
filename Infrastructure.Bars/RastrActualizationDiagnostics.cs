using System;
using System.Collections.Generic;
using System.Linq;

using ASTRALib;

using VrdoPdg.Model;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>
    /// Собирает сообщения Rastr в памяти для пояснения ошибки актуализации.
    /// Файлы протокола, снимки МТ и каталоги не создаются.
    /// </summary>
    internal sealed class RastrActualizationDiagnostics : IDisposable
    {
        /// <summary>
        /// Максимальное число последних сообщений, хранимых в памяти.
        /// </summary>
        private const int MaxMessages = 64;

        /// <summary>
        /// Объект Rastr, параметры протокола которого нужно восстановить.
        /// </summary>
        private readonly IRastr _rastr;

        /// <summary>
        /// Последние сообщения вычислителя без записи на диск.
        /// </summary>
        private readonly Queue<string> _messages = new Queue<string>();

        /// <summary>
        /// Защита очереди от одновременных обратных вызовов COM.
        /// </summary>
        private readonly object _sync = new object ();

        /// <summary>
        /// Обработчик структурированных сообщений вычислителя.
        /// </summary>
        private readonly _IRastrEvents_OnLogEventHandler _onLog;

        /// <summary>
        /// Обработчик текстовых сообщений вычислителя.
        /// </summary>
        private readonly _IRastrEvents_protEventHandler _onProtocol;

        /// <summary>
        /// Источник обратных вызовов Rastr; отсутствует без поддержки
        /// событий.
        /// </summary>
        private readonly _IRastrEvents_Event? _events;

        /// <summary>
        /// Признак установленной подписки на структурированные сообщения.
        /// </summary>
        private bool _logSubscribed;

        /// <summary>
        /// Признак установленной подписки на текстовые сообщения.
        /// </summary>
        private bool _protocolSubscribed;

        /// <summary>
        /// Признак изменения настройки передачи сообщений Rastr.
        /// </summary>
        private bool _logEnableChanged;

        /// <summary>
        /// Настройка передачи сообщений Rastr до создания подписки.
        /// </summary>
        private int _oldLogEnable;

        /// <summary>
        /// Подключает сбор сообщений только на время актуализации.
        /// </summary>
        /// <param name="rastr">
        /// Объект Rastr из рабочего STA-потока.
        /// </param>
        internal RastrActualizationDiagnostics(IRastr rastr)
        {
            _rastr = rastr;
            _onLog = (code, level, stage, table, index, description,
                form) => AddMessage(code + "; " + stage + "; " + table + "; "
                + index + "; " + description);
            _onProtocol = AddMessage;
            try
            {
                _events = rastr as _IRastrEvents_Event;
                if (_events == null)
                {
                    return;
                }

                _events.OnLog += _onLog;
                _logSubscribed = true;
                _events.prot += _onProtocol;
                _protocolSubscribed = true;
                _oldLogEnable = rastr.LogEnable;
                rastr.LogEnable = 1;
                _logEnableChanged = true;
            }
            catch (Exception exception)
            {
                AddMessage("Не удалось подключить все сообщения Rastr: "
                    + exception.Message);
            }
        }

        /// <summary>
        /// Запоминает сообщение, вытесняя самое старое при заполнении
        /// очереди.
        /// </summary>
        /// <param name="text">
        /// Текст, полученный от вычислителя.
        /// </param>
        private void AddMessage(string text)
        {
            lock (_sync)
            {
                if (_messages.Count == MaxMessages)
                {
                    _messages.Dequeue();
                }

                _messages.Enqueue(text);
            }
        }

        /// <summary>
        /// Формирует ошибку с кодом возврата и последними сообщениями Rastr.
        /// </summary>
        /// <param name="code">
        /// Неуспешный код возврата Actualize.
        /// </param>
        /// <returns>
        /// Ошибка для показа в протоколе интерфейса.
        /// </returns>
        internal VrdoException Failure(RastrRetCode code)
        {
            string details = "Actualize(1,24,0,0): " + code + " (" + (int)code
                + "). Результат не подтвержден.";
            lock (_sync)
            {
                if (_messages.Count > 0)
                {
                    details += Environment.NewLine
                        + string.Join(Environment.NewLine,
                        _messages.TakeLast(12));
                }
            }

            return new VrdoException("Актуализация МТ не завершена успешно",
                details);
        }

        /// <summary>
        /// Снимает подписки и восстанавливает настройку сообщений Rastr.
        /// Ошибка очистки не должна скрывать исходную ошибку расчета.
        /// </summary>
        public void Dispose()
        {
            try
            {
                if (_logSubscribed)
                {
                    _events!.OnLog -= _onLog;
                    _logSubscribed = false;
                }
            }
            catch (Exception)
            {
            // COM-сервер может быть уже закрыт после ошибки расчета.
            }

            try
            {
                if (_protocolSubscribed)
                {
                    _events!.prot -= _onProtocol;
                    _protocolSubscribed = false;
                }
            }
            catch (Exception)
            {
            // Освобождение остальных ресурсов продолжается.
            }

            try
            {
                if (_logEnableChanged)
                {
                    _rastr.LogEnable = _oldLogEnable;
                    _logEnableChanged = false;
                }
            }
            catch (Exception)
            {
            // У недоступного COM-сервера нельзя восстановить настройку.
            }
        }
    }
}
