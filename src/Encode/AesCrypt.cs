using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WodToolKit.Encode
{
    public static class AesCrypt
    {
        private const int IvLength = 16;
        private const PaddingMode Padding = PaddingMode.PKCS7;
        private readonly static string aesKey = "PKc7nfCGdzg62yYYOCjsA3b2dtSqS54b";// 密钥 至少32位
        public static string Encrypt(string plaintext, string key = null)
        {
            key ??= aesKey;// 如果密钥为空，使用默认密钥
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length != 32)
                throw new ArgumentException("密钥必须为32字节长度");

            using var aes = Aes.Create();
            aes.Key = keyBytes;
            aes.GenerateIV(); // 生成随机IV
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var encryptor = aes.CreateEncryptor();
            using var ms = new MemoryStream();

            // 1. 写入IV
            ms.Write(aes.IV, 0, 16);

            // 2. 处理数据
            using (var cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
            {
                byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
                cs.Write(plainBytes, 0, plainBytes.Length);
            }

            return Convert.ToBase64String(ms.ToArray());
        }

        public static string Decrypt(string ciphertext, string key = null)
        {
            key ??= aesKey;// 如果密钥为空，使用默认密钥
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length != 32)
                throw new ArgumentException("密钥长度必须为32字节", nameof(key));

            byte[] cipherBytes = Convert.FromBase64String(ciphertext);
            if (cipherBytes.Length < IvLength)
                throw new ArgumentException("无效的加密数据");

            using var aes = Aes.Create();
            aes.Key = keyBytes;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            // 提取前16字节为IV
            byte[] iv = new byte[IvLength];
            Buffer.BlockCopy(cipherBytes, 0, iv, 0, IvLength);
            aes.IV = iv;

            // 使用CryptoStream自动处理所有数据块
            using var decryptor = aes.CreateDecryptor();
            using var ms = new MemoryStream();
            using (var cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Write))
            {
                // 写入去除IV后的实际加密数据
                cs.Write(cipherBytes, IvLength, cipherBytes.Length - IvLength);
            } // 在此处自动调用FlushFinalBlock处理填充

            return Encoding.UTF8.GetString(ms.ToArray());
        }

        /// <summary>
        /// 使用 AES-GCM 认证加密（输出 Base64：nonce(12) || 密文 || 认证标签(16)）
        /// </summary>
        /// <param name="plaintext">明文</param>
        /// <param name="key">密钥，UTF8 编码后必须为 32 字节</param>
        /// <returns>Base64 编码的密文</returns>
        public static string EncryptGcm(string plaintext, string key)
        {
            if (plaintext == null)
                throw new ArgumentNullException(nameof(plaintext));
            if (key == null)
                throw new ArgumentNullException(nameof(key));

            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length != 32)
                throw new ArgumentException("密钥必须为32字节长度", nameof(key));

            byte[] nonce = new byte[12];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(nonce);
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[16];

            using (var gcm = new AesGcm(keyBytes))
            {
                gcm.Encrypt(nonce, plainBytes, cipherBytes, tag);
            }

            byte[] result = new byte[nonce.Length + cipherBytes.Length + tag.Length];
            Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
            Buffer.BlockCopy(cipherBytes, 0, result, nonce.Length, cipherBytes.Length);
            Buffer.BlockCopy(tag, 0, result, nonce.Length + cipherBytes.Length, tag.Length);
            return Convert.ToBase64String(result);
        }

        /// <summary>
        /// 解密 AES-GCM 密文并校验认证标签
        /// </summary>
        /// <param name="ciphertext">Base64 编码的密文（nonce(12) || 密文 || 认证标签(16)）</param>
        /// <param name="key">密钥，UTF8 编码后必须为 32 字节</param>
        /// <returns>明文</returns>
        /// <exception cref="CryptographicException">认证标签校验失败（数据被篡改）</exception>
        public static string DecryptGcm(string ciphertext, string key)
        {
            if (ciphertext == null)
                throw new ArgumentNullException(nameof(ciphertext));
            if (key == null)
                throw new ArgumentNullException(nameof(key));

            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            if (keyBytes.Length != 32)
                throw new ArgumentException("密钥长度必须为32字节", nameof(key));

            byte[] data;
            try
            {
                data = Convert.FromBase64String(ciphertext);
            }
            catch (FormatException ex)
            {
                throw new ArgumentException("无效的加密数据", nameof(ciphertext), ex);
            }

            const int nonceLength = 12;
            const int tagLength = 16;
            if (data.Length < nonceLength + tagLength)
                throw new ArgumentException("无效的加密数据", nameof(ciphertext));

            byte[] nonce = new byte[nonceLength];
            Buffer.BlockCopy(data, 0, nonce, 0, nonceLength);

            int cipherLength = data.Length - nonceLength - tagLength;
            byte[] cipherBytes = new byte[cipherLength];
            Buffer.BlockCopy(data, nonceLength, cipherBytes, 0, cipherLength);

            byte[] tag = new byte[tagLength];
            Buffer.BlockCopy(data, nonceLength + cipherLength, tag, 0, tagLength);

            byte[] plainBytes = new byte[cipherLength];
            try
            {
                using (var gcm = new AesGcm(keyBytes))
                {
                    gcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
                }
            }
            catch (CryptographicException ex)
            {
                throw new CryptographicException("GCM 认证失败：数据可能被篡改", ex);
            }

            return Encoding.UTF8.GetString(plainBytes);
        }
    }
}
