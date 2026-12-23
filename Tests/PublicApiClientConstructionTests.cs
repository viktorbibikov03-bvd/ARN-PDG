using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VrdoPdg.Infrastructure;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Владение HTTP-транспортами при отказе создания клиента Public API
    /// </summary>
    [TestFixture]
    public sealed class PublicApiClientConstructionTests
    {
        /// <summary>
        /// Отказ второго транспорта освобождает первый и сохраняет
        /// исходное исключение фабрики
        /// </summary>
        [Test]
        public void Constructor_SecondFactoryFailureReleasesAuthentication()
        {
            using TrackingHandler handler = new();
            using HttpClient authentication = new(handler);
            IOException cause = new("Отказ создания транспорта API");
            List<bool> calls = [];

            IOException? error = Assert.Throws<IOException>(() =>
                new PublicApiClient(new PublicApiSettings(), credentials =>
                {
                    calls.Add(credentials);
                    return credentials ? authentication : throw cause;
                }));

            Assert.That(error, Is.SameAs(cause));
            Assert.That(calls, Is.EqualTo([true, false]));
            Assert.That(handler.DisposeCalls, Is.EqualTo(1));
            Assert.That(handler.Requests, Is.Zero);
        }

        /// <summary>
        /// Отказ первого транспорта передается вызывающему коду
        /// без попытки создать второй
        /// </summary>
        [Test]
        public void Constructor_FirstFactoryFailureKeepsCause()
        {
            IOException cause = new("Отказ создания транспорта авторизации");
            int calls = 0;

            IOException? error = Assert.Throws<IOException>(() =>
                new PublicApiClient(new PublicApiSettings(), credentials =>
                {
                    Assert.That(credentials, Is.True);
                    calls++;
                    throw cause;
                }));

            Assert.That(error, Is.SameAs(cause));
            Assert.That(calls, Is.EqualTo(1));
        }

        /// <summary>
        /// Ошибка настройки уже использованного транспорта освобождает
        /// оба клиента; HTTP-запрос выполняется только через подмену
        /// </summary>
        /// <returns>Задача выполнения тестового запроса и проверок</returns>
        [Test]
        public async Task Constructor_ConfigurationFailureReleasesBothClients()
        {
            using TrackingHandler authenticationHandler = new();
            using TrackingHandler apiHandler = new();
            using HttpClient authentication = new(authenticationHandler);
            using HttpClient api = new(apiHandler);
            using HttpResponseMessage response =
                await authentication.GetAsync("https://unit.invalid/");

            Assert.Throws<InvalidOperationException>(() =>
                new PublicApiClient(new PublicApiSettings(), credentials =>
                    credentials ? authentication : api));

            Assert.That(authenticationHandler.DisposeCalls, Is.EqualTo(1));
            Assert.That(apiHandler.DisposeCalls, Is.EqualTo(1));
            Assert.That(authenticationHandler.Requests, Is.EqualTo(1));
            Assert.That(apiHandler.Requests, Is.Zero);
        }

        /// <summary>
        /// Штатные параметры HTTP сохраняются, а обработчик освобождается
        /// вместе с созданным клиентом
        /// </summary>
        /// <param name="credentials">Использовать учетную запись Windows</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Transport_ConfiguresHandlerAndTransfersOwnership(
            bool credentials)
        {
            using TrackingClientHandler handler = new();
            using (HttpClient client =
                PublicApiClient.CreateHttpClient(credentials, handler))
            {
                Assert.That(handler.UseDefaultCredentials,
                    Is.EqualTo(credentials));
                Assert.That(handler.AllowAutoRedirect, Is.False);
                Assert.That(handler.CheckCertificateRevocationList, Is.True);
                Assert.That(handler.DisposeCalls, Is.Zero);
            }

            Assert.That(handler.DisposeCalls, Is.EqualTo(1));
        }

        /// <summary>
        /// Отказ настройки обработчика не пропускает его освобождение
        /// и передает ObjectDisposedException без обертки
        /// </summary>
        [Test]
        public void Transport_ConfigurationFailureDisposesHandler()
        {
            using TrackingClientHandler handler = new();
            handler.Dispose();
            int disposedBefore = handler.DisposeCalls;

            Assert.Throws<ObjectDisposedException>(() =>
                PublicApiClient.CreateHttpClient(true, handler));

            Assert.That(handler.DisposeCalls, Is.EqualTo(disposedBefore + 1));
        }

        /// <summary>
        /// Проверка настроек выполняется до обращения к фабрике
        /// </summary>
        [Test]
        public void Constructor_InvalidSettingsDoNotCreateTransports()
        {
            PublicApiSettings settings = new() { TimeoutSeconds = 0 };
            int calls = 0;

            Assert.Throws<ArgumentException>(() =>
                new PublicApiClient(settings, _ =>
                {
                    calls++;
                    throw new AssertionException("Фабрика вызвана до проверки");
                }));

            Assert.That(calls, Is.Zero);
        }

        /// <summary>
        /// Проверяет обязательность фабрики транспортов
        /// </summary>
        [Test]
        public void Constructor_NullFactoryIsRejected()
        {
            ArgumentNullException? error =
                Assert.Throws<ArgumentNullException>(() =>
                    new PublicApiClient(new PublicApiSettings(), null!));

            Assert.That(error!.ParamName, Is.EqualTo("createClient"));
        }

        /// <summary>
        /// HTTP-подмена без сетевых обращений, учитывающая освобождение
        /// </summary>
        private sealed class TrackingHandler : HttpMessageHandler
        {
            /// <summary>
            /// Число вызовов освобождения обработчика
            /// </summary>
            public int DisposeCalls { get; private set; }

            /// <summary>
            /// Число запросов к подмене транспорта
            /// </summary>
            public int Requests { get; private set; }

            /// <summary>
            /// Возвращает успешный ответ без обращения к сети
            /// </summary>
            /// <param name="request">Тестовый запрос</param>
            /// <param name="cancellationToken">Токен отмены</param>
            /// <returns>Завершенная задача с тестовым ответом</returns>
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests++;
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK));
            }

            /// <inheritdoc />
            protected override void Dispose(bool disposing)
            {
                DisposeCalls++;
                base.Dispose(disposing);
            }
        }

        /// <summary>
        /// Штатный обработчик HTTP с учетом вызовов освобождения
        /// </summary>
        private sealed class TrackingClientHandler : HttpClientHandler
        {
            /// <summary>
            /// Число вызовов освобождения обработчика
            /// </summary>
            public int DisposeCalls { get; private set; }

            /// <inheritdoc />
            protected override void Dispose(bool disposing)
            {
                DisposeCalls++;
                base.Dispose(disposing);
            }
        }
    }
}
