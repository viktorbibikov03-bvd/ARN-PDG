using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// HTTP-контракт, срок жизни токена и ограничение повторов
    /// </summary>
    [TestFixture]
    public sealed class PublicApiClientTests
    {
        /// <summary>
        /// Проверяет содержимое Lua-запроса, заголовок Bearer и
        /// повторное использование действующего токена
        /// </summary>
        /// <returns>Задача выполнения тестового сценария и проверок
        /// его результата</returns>
        [Test]
        public async Task Request_SendsLuaAndReusesBearerToken()
        {
            int tokens = 0;
            var requests = new List<string>();
            using var client = Client(_ =>
            {
                tokens++;

                return Json(
                    "{\"access_token\":\"test-token\",\"expires_in\":600}");
            }, request =>
            {
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                Assert.That(request.RequestUri!.AbsolutePath,
                    Does.EndWith("/versions/actual/execute-script"));
                Assert.That(request.Headers.Authorization!.Scheme,
                    Is.EqualTo("Bearer"));
                Assert.That(request.Headers.Authorization.Parameter,
                    Is.EqualTo("test-token"));
                Assert.That(request.Content!.Headers.ContentType!.MediaType,
                    Is.EqualTo("application/json"));
                using var body = JsonDocument.Parse(request.Content
                    .ReadAsStringAsync().GetAwaiter().GetResult());
                Assert.That(body.RootElement.GetProperty("collectStdout")
                    .GetBoolean(), Is.True);
                Assert.That(body.RootElement.GetProperty("luaScript")
                    .GetString(), Does.Contain("VoltageControlPoint"));
                requests.Add(request.RequestUri.ToString());

                return Json("{\"value\":[]}");
            });
            Assert.That(await client.GetVoltageLimitsAsync(),
                Is.EqualTo("{\"value\":[]}"));

            await client.GetVoltageLimitsAsync();
            Assert.That(tokens, Is.EqualTo(1));
            Assert.That(requests.Count, Is.EqualTo(2));
        }

        /// <summary>
        /// Проверяет отказ авторизации без запроса модели при
        /// непригодном ответе выдачи токена
        /// </summary>
        /// <param name="response">Подготавливаемое тело
        /// HTTP-ответа авторизации</param>
        [TestCase("{}")]
        [TestCase("{\"access_token\":null}")]
        [TestCase("{\"access_token\":1}")]
        [TestCase("{\"access_token\":\" \"}")]
        public void Token_InvalidResponseDoesNotCallApi(string response)
        {
            int calls = 0;
            using var client = Client(_ => Json(response), _ =>
            {
                calls++;
                return Json("{}");
            });
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await client.GetVoltageLimitsAsync());
            Assert.That(calls, Is.Zero);
        }

        /// <summary>
        /// Проверяет отказ разбора токена без обращения к API
        /// модели при некорректном JSON
        /// </summary>
        /// <param name="response">Подготавливаемое тело HTTP-ответа
        /// авторизации</param>
        /// <exception cref="AssertionException">Неожиданное обращение
        /// к запрещенной сценарием операции считается ошибкой теста</exception>
        [TestCase("garbage")]
        [TestCase("[]")]
        public void Token_MalformedJsonFailsWithoutApi(string response)
        {
            using var client = Client(_ => Json(response), _ =>
                throw new AssertionException("API вызван без токена"));
            Assert.CatchAsync<Exception>(async () =>
                await client.GetVoltageLimitsAsync());
        }

        /// <summary>
        /// Проверяет обновление или повторное использование токена
        /// в зависимости от срока действия
        /// </summary>
        /// <param name="expiry">JSON-значение срока действия токена</param>
        /// <param name="count">Ожидаемое количество запросов нового токена</param>
        /// <returns>Задача выполнения тестового сценария и
        /// проверок его результата</returns>
        [TestCase("", 1)]
        [TestCase(",\"expires_in\":\"invalid\"", 1)]
        [TestCase(",\"expires_in\":\"NaN\"", 1)]
        [TestCase(",\"expires_in\":10000000", 1)]
        [TestCase(",\"expires_in\":0", 2)]
        [TestCase(",\"expires_in\":-100", 2)]
        public async Task Token_ExpiryControlsRefresh(string expiry, int count)
        {
            int tokens = 0;
            using var client = Client(_ =>
            {
                tokens++;
                return Json("{\"access_token\":\"test\"" + expiry + "}");
            }, _ => Json("{}"));

            await client.GetVoltageLimitsAsync();
            await client.GetVoltageLimitsAsync();
            Assert.That(tokens, Is.EqualTo(count));
        }

        /// <summary>
        /// Проверяет единственный повтор запроса с обновлением
        /// токена после HTTP 401
        /// </summary>
        /// <param name="alwaysUnauthorized">Нужно ли возвращать HTTP 401
        /// после единственного обновления токена</param>
        /// <returns>Задача выполнения тестового сценария и проверок
        /// его результата</returns>
        [TestCase(false)]
        [TestCase(true)]
        public async Task Unauthorized_RefreshesOnce(bool alwaysUnauthorized)
        {
            int tokens = 0;
            int requests = 0;
            using var client = Client(_ => Json(
                "{\"access_token\":\"token" + ++tokens + "\"}"), request =>
            {
                requests++;
                Assert.That(request.Headers.Authorization!.Parameter,
                    Is.EqualTo("token" + requests));

                return requests == 1 || alwaysUnauthorized
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : Json("success");
            });
            if (alwaysUnauthorized)
            {
                var error = Assert.ThrowsAsync<HttpRequestException>(
                    async () => await client.GetVoltageLimitsAsync())!;

                Assert.That(error.StatusCode,
                    Is.EqualTo(HttpStatusCode.Unauthorized));
            }
            else
            {
                Assert.That(await client.GetVoltageLimitsAsync(),
                    Is.EqualTo("success"));
            }
            Assert.That(tokens, Is.EqualTo(2));
            Assert.That(requests, Is.EqualTo(2));
        }

        /// <summary>
        /// Проверяет диагностирование HTTP-статуса без включения
        /// тела ответа в сообщение ошибки
        /// </summary>
        /// <param name="auth">Нужно ли имитировать HTTP-ошибку при
        /// авторизации; иначе ошибка возвращается запросом модели</param>
        [TestCase(true)]
        [TestCase(false)]
        public void HttpError_PreservesStatusAndDoesNotExposeResponse(
            bool auth)
        {
            using var client = Client(_ => auth
                ? new HttpResponseMessage(HttpStatusCode.Forbidden)
                    { Content = new StringContent("private-response") }
                : Json("{\"access_token\":\"private-token\"}"), _ =>
                new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    { Content = new StringContent("private-response") });

            var error = Assert.ThrowsAsync<HttpRequestException>(async () =>
                await client.GetVoltageLimitsAsync())!;

            Assert.That(error.StatusCode, Is.EqualTo(auth
                ? HttpStatusCode.Forbidden
                : HttpStatusCode.ServiceUnavailable));

            Assert.That(error.Message, Does.Not.Contain("private-response")
                .And.Not.Contain("private-token"));
        }

        /// <summary>
        /// Проверяет совместное использование одного токена параллельными
        /// запросами клиента
        /// </summary>
        /// <returns>Задача выполнения тестового сценария и
        /// проверок его результата</returns>
        [Test]
        public async Task ConcurrentRequests_UseOneCachedToken()
        {
            int tokens = 0;
            var started = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<HttpResponseMessage>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            using var client = new PublicApiClient(new PublicApiSettings(),
                new HttpClient(new Handler(_ =>
                {
                    Interlocked.Increment(ref tokens);
                    started.TrySetResult(true);
                    return release.Task;
                })), new HttpClient(new Handler(_ => Json("{}"))));

            Task<string>[] requests = [.. Enumerable.Range(0, 20)
                .Select(_ => client.GetVoltageLimitsAsync())];

            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));

            release.SetResult(Json(
                "{\"access_token\":\"test\",\"expires_in\":600}"));

            var responses = await Task.WhenAll(requests)
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.That(tokens, Is.EqualTo(1));
            Assert.That(responses, Is.All.EqualTo("{}"));
        }

        /// <summary>
        /// Проверяет освобождение HTTP-транспортов авторизации и API
        /// вместе с клиентом
        /// </summary>
        [Test]
        public void Dispose_OwnsBothTransports()
        {
            var auth = new Handler(_ => Json("{}"));
            var api = new Handler(_ => Json("{}"));
            var client = new PublicApiClient(new PublicApiSettings(),
                new HttpClient(auth), new HttpClient(api));
            client.Dispose();
            Assert.That(auth.Disposed && api.Disposed, Is.True);
            using var defaults = new PublicApiClient(new PublicApiSettings());
        }

        /// <summary>
        /// Проверяет чтение суток ПДГ из файла и отклонение текста,
        /// не соответствующего формату даты
        /// </summary>
        /// <param name="valid">Признак корректного содержимого
        /// файла даты ПДГ</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Model_ReadsDateFromFileAndRejectsBadDates(bool valid)
        {
            string path = Path.GetTempFileName();

            try
            {
                File.WriteAllText(path, valid ? " 171226 \r\n" : "wrong");

                var settings = new PublicApiSettings
                {
                    ScheduleDateFile = path
                };

                using var model = new PublicApiCkModel(
                    settings, new CalculationProtocol());

                if (valid)
                {
                    Assert.That(model.GetScheduleDate(),
                        Is.EqualTo(new DateTime(2026, 12, 17)));
                }
                else
                {
                    Assert.Throws<InvalidDataException>(() =>
                        model.GetScheduleDate());
                }

                Assert.That(model.UseFallbackBounds, Is.True);
                Assert.That(model.SourceName, Does.Contain("actual"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// Проверяет запрос графиков через переданный транспорт и
        /// обновление фактической версии модели
        /// </summary>
        [Test]
        public void Model_UsesInjectedTransportForScheduleRequest()
        {
            using var transport = Client(_ => Json(
                "{\"access_token\":\"test\"}"), _ => Json(
                    "{\"modelVersion\":\"7\",\"value\":[]}"));

            using var model = new PublicApiCkModel(new PublicApiSettings(),
                new CalculationProtocol(), transport);

            Assert.That(model.GetVoltageSchedule([],
                new DateTime(2026, 12, 17)), Is.Empty);
            Assert.That(model.SourceName, Does.EndWith("версия 7"));
        }

        /// <summary>
        /// Проверяет явную дату из настроек и отказ обращения при
        /// неверной конфигурации подключения
        /// </summary>
        [Test]
        public void Model_ExplicitDateAndInvalidConnectionAreValidated()
        {
            var settings = new PublicApiSettings
            {
                ScheduleDate = "2026-12-17"
            };
            using var model = new PublicApiCkModel(
                settings, new CalculationProtocol());
            Assert.That(model.GetScheduleDate(),
                Is.EqualTo(new DateTime(2026, 12, 17)));
            settings.TimeoutSeconds = 0;
            Assert.Throws<ArgumentException>(() => model.GetVoltageSchedule(
                [], new DateTime(2026, 12, 17)));
        }

        /// <summary>
        /// Проверяет отображение настроенной версии модели до
        /// первого успешного ответа API
        /// </summary>
        [Test]
        public void Model_BeforeFirstRequestUsesConfiguredVersion()
        {
            var settings = new PublicApiSettings
            {
                ModelVersion = "configured"
            };
            using var model = new PublicApiCkModel(
                settings, new CalculationProtocol());
            Assert.That(model.SourceName, Does.Contain("configured"));
        }

        /// <summary>
        /// Проверяет диагностирование пустого файла даты ПДГ
        /// </summary>
        [Test]
        public void Model_EmptyDateFileReportsInvalidDate()
        {
            string path = Path.GetTempFileName();
            try
            {
                using var model = new PublicApiCkModel(new PublicApiSettings
                    {
                    ScheduleDateFile = path
                }, new CalculationProtocol());

                Assert.Throws<InvalidDataException>(() =>
                    model.GetScheduleDate());
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// Создает клиент Public API с отдельными подменами HTTP-транспортов
        /// авторизации и запросов модели
        /// </summary>
        /// <param name="auth">Признак отказа авторизации;
        /// иначе проверяется отказ запроса модели</param>
        /// <param name="api">Обработчик HTTP-запросов к модели API</param>
        /// <returns>Клиент, который использует заданные обработчики
        /// без реального сетевого доступа</returns>
        private static PublicApiClient Client(
            Func<HttpRequestMessage, HttpResponseMessage> auth,
            Func<HttpRequestMessage, HttpResponseMessage> api)
        {
            return new PublicApiClient(new PublicApiSettings(),
                new HttpClient(new Handler(auth)),
                new HttpClient(new Handler(api)));
        }

        /// <summary>
        /// Формирует успешный HTTP-ответ с заданным содержимым JSON
        /// </summary>
        /// <param name="content">Содержимое JSON-тела успешного HTTP-ответа</param>
        /// <returns>HTTP-ответ со статусом OK и подготовленным JSON-телом</returns>
        private static HttpResponseMessage Json(string content) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(content)
            };

        /// <summary>
        /// Создает HTTP-обработчик с заданной синхронной либо асинхронной
        /// функцией ответа
        /// </summary>
        private sealed class Handler : HttpMessageHandler
        {
            /// <summary>
            /// Обработчик HTTP-запроса, возвращающий
            /// подготовленный тестом ответ
            /// </summary>
            private readonly Func<HttpRequestMessage,
                Task<HttpResponseMessage>> _send;

            /// <summary>
            /// Признак освобождения HTTP-обработчика при закрытии клиента API
            /// </summary>
            public bool Disposed { get; private set; }

            /// <summary>
            /// Создает HTTP-обработчик с заданной синхронной либо
            /// асинхронной функцией ответа
            /// </summary>
            /// <param name="send">Обработчик запроса, возвращающий
            /// подготовленный HTTP-ответ</param>
            public Handler(Func<HttpRequestMessage, HttpResponseMessage> send)
            {
                _send = request => Task.FromResult(send(request));
            }

            /// <summary>
            /// Создает HTTP-обработчик с заданной синхронной либо
            /// асинхронной функцией ответа
            /// </summary>
            /// <param name="send">Обработчик запроса, возвращающий
            /// подготовленный HTTP-ответ</param>
            public Handler(Func<HttpRequestMessage,
                Task<HttpResponseMessage>> send) { _send = send; }

            /// <summary>
            /// Передает HTTP-запрос тестовому обработчику и
            /// возвращает подготовленный ответ
            /// </summary>
            /// <param name="request">HTTP-запрос, передаваемый
            /// тестовому обработчику</param>
            /// <param name="token">Токен отмены HTTP-операции</param>
            /// <returns>Задача, содержащая подготовленный
            /// обработчиком HTTP-ответ</returns>
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken token) =>
                    _send(request);

            /// <summary>
            /// Отмечает освобождение HTTP-обработчика и вызывает
            /// очистку базового класса
            /// </summary>
            /// <param name="disposing">Признак явного освобождения
            /// управляемых ресурсов</param>
            protected override void Dispose(bool disposing)
            {
                Disposed = true;
                base.Dispose(disposing);
            }
        }
    }
}
