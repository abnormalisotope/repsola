using System;
using System.IO;
using System.Text;

namespace repsola
{
    internal class Program
    {
        static byte[] pixPattern = new byte[20] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
        static byte[] wavPattern = new byte[4] {0x64, 0x61, 0x74, 0x61}; //add 8 to offset to get data start
        static void Main(string[] args)
        {
            try
            {
                if (string.IsNullOrEmpty(args[0]))
                {
                    Console.WriteLine("repsola\nby ly (2025)\n\n-e [True/False] == Exports wave data from psola.pwv/pix, either concatenated or separated.\n-i [Rate] == Reimports separated wave data back into psola.pwv/pix.");
                    return;
                }
                switch (args[0])
                {
                    case "-e":
                        bool multi;
                        try { multi = bool.Parse(args[1]); } catch { multi = false; }
                        Export(multi);
                        break;
                    case "-i":
                        int rate;
                        try { rate = int.Parse(args[1]); } catch { rate = -1; }
                        Import(rate);
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
        static void Export(bool multi)
        {
            DateTime startTime = DateTime.Now;

            byte[] pixSampleNum = new byte[4];
            byte[] pixHeaderSize = new byte[4];
            byte[] pixSampleRate = new byte[4];
            //start reading .pix
            using (var pixFile = new FileStream("psola.pix", FileMode.Open))
            {
                pixFile.Read(pixSampleNum, 0, 4);
                pixFile.Read(pixHeaderSize, 0, 4);
                pixFile.Seek(new FileInfo("psola.pix").Length - 4, SeekOrigin.Begin);
                pixFile.Read(pixSampleRate, 0, 4);
            }
            //finish reading .pix

            byte[] pixContent = new byte[new FileInfo("psola.pix").Length];
            int sampleNum = BitConverter.ToInt32(pixSampleNum, 0);
            int headerSize = BitConverter.ToInt32(pixHeaderSize, 0);
            int samplingRate = (int)BitConverter.ToSingle(pixSampleRate, 0);

            if (multi) { Directory.CreateDirectory("pwv_wav"); }

            using (var pwvFile = new FileStream("psola.pwv", FileMode.Open))
            using (var wavStream = new MemoryStream())
            using (var infoFile = new FileStream("pwv.info", FileMode.Create))
            {
                //header size defined by 0x4~0x7 on .pix
                //header is simply the voicebank name used inside the voice.lic
                //also uses the same encryption
                var header = new byte[headerSize];
                pwvFile.Read(header, 0, headerSize);
                infoFile.Write(header, 0, headerSize);

                var sampleOffset = headerSize;

                //number of samples defined by 0x0~0x3 on .pix
                for (int i = 0; i < sampleNum; i++)
                {
                    Console.Clear();
                    Console.WriteLine("Exporting...");
                    Console.WriteLine("Multi file: " + multi);
                    ProgressBar(i, sampleNum);

                    //samples divided in 3 segments ??
                    //first segment is always 0x32
                    byte[] Seg1 = new byte[50];
                    pwvFile.Read(Seg1, 0, Seg1.Length);
                    infoFile.Write(Seg1, 0, Seg1.Length);

                    //second segment is defined by last 2 bytes from the 1st segment times 6
                    var num1 = BitConverter.ToInt16(Seg1, Seg1.Length - 2) * 6;
                    //its important to add 2 so the size of the wave segment is also present
                    byte[] Seg2 = new byte[num1 + 2];
                    pwvFile.Read(Seg2, 0, Seg2.Length);
                    infoFile.Write(Seg2, 0, Seg2.Length);

                    //wave segment is defined by last 2 bytes from the 2nd segment times 2
                    var num2 = BitConverter.ToInt16(Seg2, Seg2.Length - 2) * 2;
                    byte[] SegW = new byte[num2];
                    pwvFile.Read(SegW, 0, SegW.Length);
                    wavStream.Write(SegW, 0, SegW.Length);

                    if (multi) { GenerateWAV("pwv_wav/section_" + i.ToString("D" + sampleNum.ToString().Length) + ".wav", SegW, samplingRate, 1); }
                }
                if (!multi) { GenerateWAV("pwv.wav", wavStream.ToArray(), samplingRate, 1); }
            }

            using (var pixFile = new FileStream("psola.pix", FileMode.Open))
            using (var infoFile = new FileStream("pix.info", FileMode.Create))
            {
                infoFile.Write(pixSampleNum, 0, pixSampleNum.Length);
                infoFile.Write(pixHeaderSize, 0, pixHeaderSize.Length);

                int originalSize = Convert.ToInt32(new FileInfo("psola.pix").Length);
                var pixOriginalSize = BitConverter.GetBytes(originalSize);
                infoFile.Write(pixOriginalSize, 0, pixOriginalSize.Length);

                var new_sampleNum = sampleNum * 4 + 4;
                pixFile.Seek(new_sampleNum, SeekOrigin.Begin);
                var buffer = new byte[8388608];
                var dataRead = pixFile.Read(buffer, 0, buffer.Length);
                infoFile.Write(buffer, 0, dataRead);
            }

            var timeElapsed = DateTime.Now - startTime;
            Console.WriteLine("Time used for processing: " + timeElapsed.ToString("mm\\:ss"));
            Console.WriteLine("Done!");
            Console.ReadKey();
        }
        static void Import(int newSamplingRate)
        {
            var startTime = DateTime.Now;

            byte[] pixSampleNum = new byte[4];
            byte[] pixHeaderSize = new byte[4];
            byte[] pixOriginalSize = new byte[4];
            byte[] pixSamplingRate = new byte[4];
            using (var pixFile = new FileStream("pix.info", FileMode.Open))
            {
                pixFile.Read(pixSampleNum, 0, 4);
                pixFile.Read(pixHeaderSize, 0, 4);
                pixFile.Read(pixOriginalSize, 0, 4);
                pixFile.Seek(new FileInfo("pix.info").Length - 4, SeekOrigin.Begin);
                pixFile.Read(pixSamplingRate, 0, 4);
            }

            int sampleNum = BitConverter.ToInt32(pixSampleNum, 0);
            int headerSize = BitConverter.ToInt32(pixHeaderSize, 0);
            int originalSize = BitConverter.ToInt32(pixOriginalSize, 0);
            int samplingRate = (int)BitConverter.ToSingle(pixSamplingRate, 0);

            if (newSamplingRate == -1) { newSamplingRate = samplingRate; }
            double resamplingFactor = (double)newSamplingRate/(double)samplingRate;
            //resamplingFactor = Math.Round(resamplingFactor, 2);

            byte[] pixContent = new byte[originalSize];

            using (var pwvFile = new FileStream("psola-gen.pwv", FileMode.Create))
            using (var infoFile = new FileStream("pwv.info", FileMode.Open))
            {
                var header = new byte[headerSize];
                infoFile.Read(header, 0, headerSize);
                pwvFile.Write(header, 0, headerSize);

                var sampleOffset = headerSize;

                for (int i = 0; i < sampleNum; i++)
                {
                    Console.Clear();
                    Console.WriteLine("Importing...");
                    Console.WriteLine("Sampling Rate: " + newSamplingRate);
                    ProgressBar(i, sampleNum);

                    byte[] Seg1 = new byte[50];
                    infoFile.Read(Seg1, 0, Seg1.Length);
                    pwvFile.Write(Seg1, 0, Seg1.Length);

                    var num1 = BitConverter.ToInt16(Seg1, Seg1.Length - 2) * 6;
                    byte[] Seg2 = new byte[num1];
                    infoFile.Read(Seg2, 0, Seg2.Length);

                    // uint16, pattern is N Y Y
                    int y = 0;
                    for (int j = 0; j < Seg2.Length; j += 2)
                    {
                        var bytes = new byte[2] { Seg2[j], Seg2[j + 1] };
                        var num = (double)BitConverter.ToInt16(bytes, 0);
                        if ( j / 2 % 3 == 0) { continue; }
                        num = num * resamplingFactor;
                        //num = Math.Ceiling(num);
                        num = Math.Round(num, 0);
                        bytes = BitConverter.GetBytes((short)num);
                        Seg2[j] = bytes[0];
                        Seg2[j + 1] = bytes[1];
                    }

                    pwvFile.Write(Seg2, 0, Seg2.Length);
                    infoFile.Read(Seg2, 0, 2);

                    var wav = File.ReadAllBytes("pwv_wav/section_" + i.ToString("D" + sampleNum.ToString().Length) + ".wav");
                    var wavOffset = SearchPattern(wav, wavPattern) + 8;
                    byte[] wavData = new byte[wav.Length - wavOffset];
                    Buffer.BlockCopy(wav, wavOffset, wavData, 0, wavData.Length);

                    var SegWSize = BitConverter.GetBytes((short)(wavData.Length / 2));
                    pwvFile.Write(SegWSize, 0, SegWSize.Length);

                    var num2 = wavData.Length;
                    pwvFile.Write(wavData, 0, wavData.Length);

                    //for generating the first half of the pix later
                    sampleOffset = sampleOffset + 52 + num1 + num2;
                    int n = 0;
                    foreach (byte b in BitConverter.GetBytes(sampleOffset))
                    {
                        pixContent[(i * 4) + n] = b;
                        n++;
                    }
                }
            }

            byte[] new_pix = new byte[pixSampleNum.Length + pixHeaderSize.Length + pixContent.Length];
            Buffer.BlockCopy(pixSampleNum, 0, new_pix, 0, pixSampleNum.Length);
            Buffer.BlockCopy(pixHeaderSize, 0, new_pix, pixSampleNum.Length, pixHeaderSize.Length);
            Buffer.BlockCopy(pixContent, 0, new_pix, pixSampleNum.Length + pixHeaderSize.Length, pixContent.Length);

            using (var infoFile = new FileStream("pix.info", FileMode.Open))
            using (var new_pixFile = new FileStream("psola-gen.pix", FileMode.Create))
            {
                var new_sampleNum = sampleNum * 4 + 4;
                new_pixFile.Write(new_pix, 0, new_sampleNum);

                infoFile.Seek(12, SeekOrigin.Begin);
                var buffer = new byte[8388608];
                var dataRead = infoFile.Read(buffer, 0, buffer.Length);
                var pixOffset = SearchPattern(buffer, pixPattern);

                new_pixFile.Write(buffer, 0, pixOffset);

                byte[] pixIndex = new byte[new FileInfo("pix.info").Length - 12 - pixOffset - 4];
                Buffer.BlockCopy(buffer, pixOffset, pixIndex, 0, pixIndex.Length);

                for (int i = 0; i < pixIndex.Length; i += 2)
                {
                    var bytes = new byte[2] { pixIndex[i], pixIndex[i+1] };
                    var num = (double)BitConverter.ToInt16(bytes, 0);
                    num = num * resamplingFactor;
                    num = Math.Round(num, 0);
                    bytes = BitConverter.GetBytes((short)num);
                    pixIndex[i] = bytes[0];
                    pixIndex[i+1] = bytes[1];
                }

                new_pixFile.Write(pixIndex, 0, pixIndex.Length);
                new_pixFile.Write(BitConverter.GetBytes((float)newSamplingRate), 0, 4);
            }

            var timeElapsed = DateTime.Now - startTime;
            Console.WriteLine("Time used for processing: " + timeElapsed.ToString("mm\\:ss"));
            Console.WriteLine("Done!");
            Console.ReadKey();
        }

        static void GenerateWAV(string filePath, byte[] audioData, int sampleRate, short channels)
        {
            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(fs))
            {
                int byteRate = sampleRate * channels * 2;
                int subChunk2Size = audioData.Length;
                int chunkSize = 36 + subChunk2Size;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(chunkSize);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1); 
                writer.Write(channels);
                writer.Write(sampleRate);
                writer.Write(byteRate);
                writer.Write((short)(channels * 2));
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(subChunk2Size);
                writer.Write(audioData);
            }
        }
        static int SearchPattern(byte[] data, byte[] pattern)
        {
            var length = pattern.Length;
            var size = data.Length - length;
            for (var i = 0; i <= size; i++)
            {
                var k = 0;
                for (; k < length; k++)
                {
                    if (pattern[k] != data[i + k]) break;
                }
                if (k == length) return i;
            }
            return -1;
        }
        static void ProgressBar(int current, int maximum)
        {
            char[] chars = new char[20] { '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', '-', };
            var per = current * 100.0 / maximum;
            per = Math.Round(per, 0);
            var bars = per / 5;
            for (var i = 0; i < bars; i++)
            {
                chars[i] = '#';
            }
            Console.WriteLine("[" + new string(chars) + "] " + per + "%");
            Console.WriteLine(current + "/" + maximum);
        }
    }
}
