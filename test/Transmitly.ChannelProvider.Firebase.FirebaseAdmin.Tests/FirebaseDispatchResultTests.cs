// Copyright (c) Code Impressions, LLC. All Rights Reserved.
//
//  Licensed under the Apache License, Version 2.0 (the "License")
//  you may not use this file except in compliance with the License.
//  You may obtain a copy of the License at
//
//      http://www.apache.org/licenses/LICENSE-2.0
//
//  Unless required by applicable law or agreed to in writing, software
//  distributed under the License is distributed on an "AS IS" BASIS,
//  WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
//  See the License for the specific language governing permissions and
//  limitations under the License.

using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.Http;
using System.Text;

namespace Transmitly.ChannelProvider.Firebase.FirebaseAdmin.Tests;

[TestClass]
public sealed class FirebaseDispatchResultTests
{
	/// <summary>
	/// Preserves the SDK exception for consumers that need structured errors, alongside the existing detail text.
	/// </summary>
	[TestMethod]
	public async Task FailedSend_PreservesOriginalExceptionAndStatusDetail()
	{
		var response = await SendAsync(HttpStatusCode.NotFound, """
			{
			  "error": {
			    "code": 404,
			    "status": "NOT_FOUND",
			    "message": "Requested entity was not found.",
			    "details": [{ "@type": "type.googleapis.com/google.firebase.fcm.v1.FcmError", "errorCode": "UNREGISTERED" }]
			  }
			}
			""");

		IDispatchResult result = new FirebaseDispatchResult(response);

		Assert.IsNotNull(response.Exception);
		Assert.AreSame(response.Exception, result.Exception);
		Assert.AreEqual(MessagingErrorCode.Unregistered, response.Exception.MessagingErrorCode);
		Assert.AreEqual(HttpStatusCode.NotFound, response.Exception.HttpResponse.StatusCode);
		Assert.AreEqual("Requested entity was not found.", result.Status.Detail);
		Assert.IsTrue(result.Status.IsFailure());
	}

	/// <summary>
	/// Keeps successful sends free of exceptions and retains the Firebase message ID.
	/// </summary>
	[TestMethod]
	public async Task SuccessfulSend_PreservesMessageIdWithoutException()
	{
		var response = await SendAsync(HttpStatusCode.OK, """{"name":"projects/test/messages/123"}""");

		IDispatchResult result = new FirebaseDispatchResult(response);

		Assert.IsNull(result.Exception);
		Assert.AreEqual("projects/test/messages/123", result.ResourceId);
		Assert.IsTrue(result.Status.IsSuccess());
	}

	/// <summary>
	/// Uses the Firebase SDK to build a real send response without contacting Firebase.
	/// </summary>
	private static async Task<SendResponse> SendAsync(HttpStatusCode status, string body)
	{
		var app = FirebaseApp.Create(new AppOptions
		{
			ProjectId = "test",
			Credential = GoogleCredential.FromAccessToken("test"),
			HttpClientFactory = new TestHttpClientFactory(status, body)
		}, Guid.NewGuid().ToString("N"));
		try
		{
			var batch = await FirebaseMessaging.GetMessaging(app).SendEachAsync([new Message { Fid = "test-fid" }]);
			return batch.Responses.Single();
		}
		finally
		{
			app.Delete();
		}
	}

	private sealed class TestHttpClientFactory(HttpStatusCode status, string body) : Google.Apis.Http.HttpClientFactory
	{
		/// <summary>
		/// Routes all SDK requests to the in-memory response handler.
		/// </summary>
		protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => new TestHandler(status, body);
	}

	private sealed class TestHandler(HttpStatusCode status, string body) : HttpMessageHandler
	{
		/// <summary>
		/// Returns the specified Firebase HTTP response for the test.
		/// </summary>
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
	}
}
