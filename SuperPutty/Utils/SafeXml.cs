/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in
 * all copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
 * THE SOFTWARE.
 */

using System;
using System.IO;
using System.Xml;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Creates hardened XML readers and documents with DTD processing prohibited
    /// and external entity resolution disabled to prevent XXE and DTD DoS attacks.
    /// </summary>
    public static class SafeXml
    {
        public static XmlReaderSettings CreateReaderSettings()
        {
            return new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = false,
                IgnoreWhitespace = false,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = 16 * 1024 * 1024
            };
        }

        public static XmlReader CreateReader(string filePath)
        {
            if (filePath == null) throw new ArgumentNullException(nameof(filePath));
            var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                return XmlReader.Create(stream, CreateReaderSettings());
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public static XmlReader CreateReader(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            return XmlReader.Create(stream, CreateReaderSettings());
        }

        public static XmlReader CreateReader(TextReader textReader)
        {
            if (textReader == null) throw new ArgumentNullException(nameof(textReader));
            return XmlReader.Create(textReader, CreateReaderSettings());
        }

        public static XmlDocument LoadDocument(string filePath)
        {
            if (filePath == null) throw new ArgumentNullException(nameof(filePath));
            var document = new XmlDocument
            {
                XmlResolver = null
            };
            using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (XmlReader reader = XmlReader.Create(stream, CreateReaderSettings()))
            {
                document.Load(reader);
            }
            return document;
        }

        public static XmlDocument LoadDocumentFromXml(string xml)
        {
            if (xml == null) throw new ArgumentNullException(nameof(xml));
            var document = new XmlDocument
            {
                XmlResolver = null
            };
            using (StringReader stringReader = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(stringReader, CreateReaderSettings()))
            {
                document.Load(reader);
            }
            return document;
        }
    }
}
