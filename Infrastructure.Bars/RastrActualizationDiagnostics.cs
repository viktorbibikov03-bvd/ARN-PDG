using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using ASTRALib;

using VrdoPdg.Model;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>Перехватывает сообщения Rastr; при ошибке сохраняет протокол и диагностическую МТ.</summary>
    internal sealed class RastrActualizationDiagnostics : IDisposable
    {
        private const int MaxLines = 20000;
        private readonly IRastr _rastr;
        private readonly List<string> _lines = new List<string>();
        private readonly object _sync = new object();
        private readonly _IRastrEvents_OnLogEventHandler _onLog;
        private readonly _IRastrEvents_protEventHandler _onProtocol;
        private readonly _IRastrEvents_Event? _events;
        private bool _logSubscribed;
        private bool _protocolSubscribed;
        private bool _logEnableChanged;
        private int _oldLogEnable;
        private bool _truncated;
        private readonly List<string> _directories = new List<string>();
        private readonly List<string> _writeErrors = new List<string>();
        private StreamWriter? _writer;

        internal RastrActualizationDiagnostics(IRastr rastr, string? preferredDirectory = null)
        {
            _rastr = rastr;
            string run = DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N");
            if (!string.IsNullOrWhiteSpace(preferredDirectory)) _directories.Add(Path.Combine(preferredDirectory, run));
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local)) _directories.Add(Path.Combine(local, "VrdoPdg", "Diagnostics", run));
            try { _directories.Add(Path.Combine(Path.GetTempPath(), "VRDO_Actualize_Diagnostics", run)); }
            catch (Exception exception) { _writeErrors.Add(exception.Message); }
            OpenLiveLog();
            Note("Диагностика подключена; версия сохранения LOG-SAVE-2. Лог создается до вызова Actualize.");
            _onLog = (code, level, stage, table, index, description, form) => Note(
                "OnLog: code=" + code + "; level=" + level + "; stage=" + stage
                + "; table=" + table + "; index=" + index + "; " + description + "; form=" + form);
            _onProtocol = text => Note("prot: " + text);
            try
            {
                _events = rastr as _IRastrEvents_Event;
                if (_events == null)
                {
                    Note("События _IRastrEvents_Event недоступны. Для анализа используйте также diagnostic_failed.mptsmz.");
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
                // Ошибка подключения протокола не заменяет результат математического расчета.
                Note("Не удалось полностью подключить протокол Rastr: " + exception.Message);
            }
        }

        internal void Note(string text)
        {
            lock (_sync)
            {
                if (_lines.Count < MaxLines) _lines.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + text);
                else _truncated = true;
                try { _writer?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + text); }
                catch (Exception exception)
                {
                    _writeErrors.Add(exception.Message);
                    CloseWriter();
                }
            }
        }

        private void OpenLiveLog()
        {
            foreach (string directory in _directories)
            {
                try
                {
                    Directory.CreateDirectory(directory);
                    var stream = new FileStream(Path.Combine(directory, "native_actualize.log"),
                        FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                    _writer = new StreamWriter(stream, new UTF8Encoding(true)) { AutoFlush = true };
                    return;
                }
                catch (Exception exception) { _writeErrors.Add(directory + ": " + exception.Message); }
            }
        }

        private void CloseWriter()
        {
            try { _writer?.Dispose(); } catch (Exception exception) { _writeErrors.Add(exception.Message); }
            _writer = null;
        }

        private string? PersistLog()
        {
            lock (_sync)
            {
                CloseWriter();
                foreach (string directory in _directories)
                {
                    try
                    {
                        Directory.CreateDirectory(directory);
                        string path = Path.Combine(directory, "native_actualize.log");
                        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 4096, true))
                            {
                                writer.WriteLine("LOG-SAVE-2. Результат Actualize не подтвержден.");
                                writer.WriteLine("Усечение протокола: " + _truncated);
                                foreach (string error in _writeErrors) writer.WriteLine("Ошибка записи/резервный путь: " + error);
                                foreach (string line in _lines) writer.WriteLine(line);
                            }
                            stream.Flush(true);
                        }
                        if (!File.Exists(path) || new FileInfo(path).Length == 0)
                            throw new IOException("Файл протокола не создан или пуст.");
                        return path;
                    }
                    catch (Exception exception) { _writeErrors.Add(directory + ": " + exception.Message); }
                }
                return null;
            }
        }

        internal VrdoException Failure(RastrRetCode code)
        {
            Note("RESULT: Actualize(1,24,0,0) = " + code + " (" + (int)code + ")");
            // Сначала записываем и проверяем текстовый лог. Сохранение большой/поврежденной
            // МТ не должно препятствовать получению сообщений расчета.
            string? log = PersistLog();
            string? model = log == null ? null : Path.Combine(Path.GetDirectoryName(log)!, "diagnostic_failed.mptsmz");
            bool modelSaved = false;
            if (model != null)
            {
                try
                {
                    _rastr.Save(model, string.Empty);
                    modelSaved = File.Exists(model) && new FileInfo(model).Length > 0;
                    Note(modelSaved ? "Сохранена диагностическая МТ: " + model
                        : "Rastr.Save не создал диагностический файл МТ.");
                }
                catch (Exception exception) { Note("Не удалось сохранить диагностическую МТ: " + exception.Message); }
                log = PersistLog() ?? log;
            }
            string details = "Actualize(1,24,0,0): " + code + " (" + (int)code + "). Результат не подтвержден. [LOG-SAVE-2]";
            details += log != null ? "\nПротокол Rastr: " + log : "\nПротокол не сохранен: " + string.Join("; ", _writeErrors);
            if (modelSaved) details += "\nДиагностическая МТ: " + model;
            if (log == null)
            {
                lock (_sync) details += "\n" + string.Join("\n", _lines.TakeLast(12));
            }
            return new VrdoException("Актуализация МТ не завершена успешно", details);
        }

        public void Dispose()
        {
            // Ошибки освобождения подписок не должны скрывать AST_NB или другой код расчета.
            try { if (_logSubscribed) _events!.OnLog -= _onLog; } catch { }
            try { if (_protocolSubscribed) _events!.prot -= _onProtocol; } catch { }
            try { if (_logEnableChanged) _rastr.LogEnable = _oldLogEnable; } catch { }
            lock (_sync) CloseWriter();
        }
    }
}
