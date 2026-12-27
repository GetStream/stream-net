using Stream.Utils;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Stream
{
    public interface IToken
    {
        string CreateUserToken(string userId, IDictionary<string, object> extraData = null);

        string For(object payload);
    }

    public static class TokenFactory
    {
        public static IToken For(string apiSecretOrToken)
        {
            return apiSecretOrToken.Contains(".")
                ? (IToken)new Token(apiSecretOrToken)
                : (IToken)new Secret(apiSecretOrToken);
        }
    }

    public class Token : IToken
    {
        private readonly string _sessionToken;

        public Token(string sessionToken)
        {
            _sessionToken = sessionToken;
        }

        public string CreateUserToken(string userId, IDictionary<string, object> extraData = null)
        {
            throw new InvalidOperationException("Clients connecting using a user token cannot create additional user tokens");
        }

        public string For(object payload) => _sessionToken;
    }

    public class Secret : IToken
    {
        private readonly string _apiSecret;
        private static readonly object JWTHeader = new
        {
            typ = "JWT",
            alg = "HS256",
        };

        public Secret(string apiSecret)
        {
            _apiSecret = apiSecret;
        }

        private static string Base64UrlEncode(byte[] input)
        {
            return Convert.ToBase64String(input)
                    .Replace('+', '-')
                    .Replace('/', '_')
                    .Trim('=');
        }

        public string CreateUserToken(string userId, IDictionary<string, object> extraData = null)
        {
            // A token whose user_id is null or empty is not a user token.
            if (string.IsNullOrEmpty(userId))
                throw new ArgumentException("User ID cannot be null or empty.", nameof(userId));

            var payload = new Dictionary<string, object>
            {
                { "user_id", userId },
            };

            if (extraData != null)
            {
                // The API reads claim names ignoring case, so "User_ID" is a second user id.
                foreach (var name in extraData.Keys)
                {
                    if (string.Equals(name, "user_id", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Extra data must not set user_id.", nameof(extraData));
                }

                extraData.ForEach(x => payload[x.Key] = x.Value);
            }

            return For(payload);
        }

        public string For(object payload)
        {
            var segments = new List<string>();

            byte[] headerBytes = Encoding.UTF8.GetBytes(StreamJsonConverter.SerializeObject(JWTHeader));
            byte[] payloadBytes = Encoding.UTF8.GetBytes(StreamJsonConverter.SerializeObject(payload));

            segments.Add(Base64UrlEncode(headerBytes));
            segments.Add(Base64UrlEncode(payloadBytes));

            var stringToSign = string.Join(".", segments);
            var bytesToSign = Encoding.UTF8.GetBytes(stringToSign);

            using (var sha = new HMACSHA256(Encoding.UTF8.GetBytes(_apiSecret)))
            {
                byte[] signature = sha.ComputeHash(bytesToSign);
                segments.Add(Base64UrlEncode(signature));
            }

            return string.Join(".", segments);
        }
    }
}
