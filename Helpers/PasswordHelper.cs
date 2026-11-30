using System;
using System.Security.Cryptography;
using System.Text;

namespace TourwebsiteFYP.Helpers
{
    public static class PasswordHelper
    {
        private const int SaltSize = 16;
        private const int KeySize = 32;
        private const int Iterations = 100_000;

        public static string HashPassword(string password)
        {
            if (password == null)
                throw new ArgumentNullException(nameof(password));

            byte[] salt = new byte[SaltSize];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            byte[] key = Pbkdf2Sha256(password, salt, Iterations, KeySize);
            return Convert.ToBase64String(salt) + "." + Convert.ToBase64String(key);
        }

        public static bool VerifyPassword(string password, string storedHash)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
                return false;

            var parts = storedHash.Split('.');
            if (parts.Length != 2)
                return false;

            byte[] salt;
            byte[] expectedHash;
            try
            {
                salt = Convert.FromBase64String(parts[0]);
                expectedHash = Convert.FromBase64String(parts[1]);
            }
            catch (FormatException)
            {
                return false;
            }

            if (salt.Length < 8 || expectedHash.Length == 0)
                return false;

            byte[] actualHash = Pbkdf2Sha256(password, salt, Iterations, expectedHash.Length);
            return FixedTimeEquals(actualHash, expectedHash);
        }

        /// <summary>
        /// RFC 2898 PBKDF2-HMAC-SHA256 implemented via HMACSHA256 so it produces
        /// identical output to Rfc2898DeriveBytes(..., HashAlgorithmName.SHA256)
        /// without requiring .NET Framework 4.7.2+ at runtime.
        /// </summary>
        private static byte[] Pbkdf2Sha256(string password, byte[] salt, int iterations, int outputBytes)
        {
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
            byte[] result = new byte[outputBytes];
            int resultOffset = 0;

            using (var hmac = new HMACSHA256(passwordBytes))
            {
                int hashLen = hmac.HashSize / 8;
                int blockCount = (outputBytes + hashLen - 1) / hashLen;
                byte[] saltAndBlock = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, saltAndBlock, 0, salt.Length);

                for (int block = 1; block <= blockCount; block++)
                {
                    saltAndBlock[salt.Length]     = (byte)(block >> 24);
                    saltAndBlock[salt.Length + 1] = (byte)(block >> 16);
                    saltAndBlock[salt.Length + 2] = (byte)(block >> 8);
                    saltAndBlock[salt.Length + 3] = (byte)block;

                    byte[] u = hmac.ComputeHash(saltAndBlock);
                    byte[] t = (byte[])u.Clone();

                    for (int i = 1; i < iterations; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < hashLen; j++)
                            t[j] ^= u[j];
                    }

                    int bytesToCopy = Math.Min(hashLen, outputBytes - resultOffset);
                    Buffer.BlockCopy(t, 0, result, resultOffset, bytesToCopy);
                    resultOffset += bytesToCopy;
                }
            }

            return result;
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}