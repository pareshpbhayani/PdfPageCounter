using iTextSharp.text.pdf;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PdfPageCounter
{
    public partial class FrmHome : Form
    {
        //private delegate void ProgressHandler(string);

        class UnsortedFilesInfo
        {
            public string FileName { get; set; }
            public string FilePath { get; set; }
        }

        class SortedFilesInfo
        {
            public int FileName { get; set; }
            public string FullFileName { get; set; }
            public string FilePath { get; set; }
        }

        public FrmHome()
        {
            InitializeComponent();
        }

        private void FrmHome_Load(object sender, EventArgs e)
        {
        }

        private void btnBrowse_Click(object sender, EventArgs e)
        {
            using (var dailog = new FolderBrowserDialog())
            {
                dailog.ShowDialog();
                txtFolderPath.Text = dailog.SelectedPath;
                lblProcessStatus.Visible = false;
                txtTotalCount.Text = "Wait...";
                progressBar1.Value = 0;
                lblProcessStatus.Text = "Process completed!";
                lblProcessStatus.ForeColor = Color.Green;
            }
            Thread pageCounterThread = new Thread(() => CountFileAndPages(txtFolderPath.Text));
            pageCounterThread.Start();
        }

        private void CountFileAndPages(string folderPath)
        {
            if (!string.IsNullOrEmpty(folderPath))
            {
                bool directoryWise = chkDirectoryWise.Checked;
                bool countMissing = chkCountMissing.Checked;

                var files = Directory.GetFiles(folderPath, "*.pdf", SearchOption.AllDirectories);
                int fileCounter = files.Length;

                List<SortedFilesInfo> sortedFilesList = new();
                List<UnsortedFilesInfo> unsortedFilesList = new();
                char[] separators = { '-', '_', '(' };

                foreach (var item in files)
                {
                    var fileName = Path.GetFileNameWithoutExtension(item);

                    if (int.TryParse(fileName.Split(separators)[0], out int number))
                        sortedFilesList.Add(new SortedFilesInfo { FileName = number, FullFileName = fileName, FilePath = item });
                    else
                        unsortedFilesList.Add(new UnsortedFilesInfo { FileName = fileName, FilePath = item });
                }

                sortedFilesList = sortedFilesList.OrderBy(o => o.FileName).ToList();

                Dictionary<string, int> pages = new();
                ReadPages(sortedFilesList.Select(f => f.FilePath), pages, fileCounter);
                ReadPages(unsortedFilesList.Select(f => f.FilePath), pages, fileCounter);

                var sortedRead = sortedFilesList.Where(f => pages.ContainsKey(f.FilePath))
                                                .Select(f => (Name: f.FullFileName, FilePath: f.FilePath))
                                                .ToList();
                var unsortedRead = unsortedFilesList.Where(f => pages.ContainsKey(f.FilePath))
                                                    .Select(f => (Name: f.FileName, FilePath: f.FilePath))
                                                    .ToList();

                int totalSortedPages = sortedRead.Sum(f => pages[f.FilePath]);
                int totalUnsortedPages = unsortedRead.Sum(f => pages[f.FilePath]);
                int pageCounter = totalSortedPages + totalUnsortedPages;

                string filePath = "Scan Report.txt";
                string filePath2 = "Missing Report.txt";

                using (StreamWriter writer = new StreamWriter(filePath, false))
                {
                    writer.WriteLine("-------------- Files with number --------------");
                    WriteSection(writer, sortedRead, pages, folderPath, directoryWise, 0, 5);

                    writer.WriteLine("-------------- Unknown or Files with name --------------");
                    WriteSection(writer, unsortedRead, pages, folderPath, directoryWise, sortedRead.Count, 4);

                    writer.WriteLine("-------------- -------------- --------------");

                    if (directoryWise)
                    {
                        var folders = sortedRead.Concat(unsortedRead)
                                                .GroupBy(f => GetFolderName(folderPath, f.FilePath))
                                                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                                                .ToList();

                        writer.WriteLine($"Total Directories: {folders.Count}");
                        writer.WriteLine("Directory".PadRight(48) + "Pages");

                        foreach (var folder in folders)
                            writer.WriteLine($"{folder.Key} ".PadRight(46, '-') + "> " + folder.Sum(f => pages[f.FilePath]));

                        writer.WriteLine();
                        writer.WriteLine();
                    }

                    writer.WriteLine($"Total Number Files: {sortedRead.Count} | Total Number Pages: {totalSortedPages}");
                    writer.WriteLine($"Total Unknown : {unsortedRead.Count} | Total Unknown Pages: {totalUnsortedPages}");
                    writer.WriteLine($"Total Files: {fileCounter} | Total Pages: {pageCounter}");
                }

                if (countMissing)
                {
                    StringBuilder missingReport = new();
                    int previous = 0;
                    int totalMissing = 0;

                    foreach (var item in sortedFilesList.Where(f => pages.ContainsKey(f.FilePath)))
                    {
                        int missing = item.FileName - previous - 1;
                        if (missing > 0)
                        {
                            totalMissing += missing;
                            missingReport.AppendLine($"{previous + 1,-20} to {item.FileName - 1,-20} = {missing,-5}");
                        }
                        previous = item.FileName;
                    }

                    missingReport.AppendLine();
                    missingReport.AppendLine("----------------------------");
                    missingReport.AppendLine($"Total Missing = {totalMissing}");
                    File.WriteAllText(filePath2, missingReport.ToString());
                }

                txtTotalCount.BeginInvoke(() =>
                {
                    txtTotalCount.Text = "Files: " + fileCounter + " | Pages: " + pageCounter;
                });

                lblProcessStatus.BeginInvoke(() =>
                {
                    lblProcessStatus.Visible = true;
                });

                Process.Start("notepad.exe", filePath);
                if (countMissing)
                {
                    Process.Start("notepad.exe", filePath2);
                }
            }
        }
        
        private void ReadPages(IEnumerable<string> paths, Dictionary<string, int> pages, int totalFiles)
        {
            foreach (var path in paths)
            {
                try
                {
                    using (PdfReader pdfReader = new PdfReader(new RandomAccessFileOrArray(path), null))
                    {
                        pages[path] = pdfReader.NumberOfPages;
                    }

                    int percent = pages.Count * 100 / totalFiles;
                    progressBar1.BeginInvoke(() => progressBar1.Value = percent);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message + Environment.NewLine + path, "PDF Page Counter", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    lblProcessStatus.BeginInvoke(() =>
                    {
                        lblProcessStatus.ForeColor = Color.Red;
                        lblProcessStatus.Text = "Error! Operation breaked.";
                    });
                    break;
                }
            }
        }

        private static void WriteSection(StreamWriter writer, List<(string Name, string FilePath)> files,
            Dictionary<string, int> pages, string rootPath, bool directoryWise, int startNumber, int numberWidth)
        {
            void WriteFile(int number, (string Name, string FilePath) file) =>
                writer.WriteLine(number.ToString().PadRight(numberWidth) + file.Name.PadRight(60) + "\t>\t" + pages[file.FilePath]);

            if (!directoryWise)
            {
                foreach (var file in files)
                    WriteFile(++startNumber, file);
                return;
            }

            var folders = files.GroupBy(f => GetFolderName(rootPath, f.FilePath))
                               .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

            foreach (var folder in folders)
            {
                writer.WriteLine($"# {folder.Key}");

                int number = 0;
                foreach (var file in folder)
                    WriteFile(++number, file);

                writer.WriteLine("-------------- Total Pages --------------------------------------------->\t" + folder.Sum(f => pages[f.FilePath]));
                writer.WriteLine();
            }
        }

        private static string GetFolderName(string rootPath, string filePath)
        {
            string relative = Path.GetRelativePath(rootPath, Path.GetDirectoryName(filePath)!);
            return relative == "." ? new DirectoryInfo(rootPath).Name : relative;
        }

    }
}