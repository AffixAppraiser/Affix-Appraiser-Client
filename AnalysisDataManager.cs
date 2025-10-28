using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PoECompanionClient
{
    /// <summary>
    /// Manages saving, loading, and retrieving item analysis data stored in date-based JSON files.
    /// Each file corresponds to a specific date and contains all items analyzed on that date.
    /// </summary>
    public class AnalysisDataManager
    {
        private readonly string resourcesFolder;

        /// <summary>
        /// Initializes a new instance of the AnalysisDataManager class.
        /// </summary>
        /// <param name="resourcesFolder">The folder where analysis data files will be stored</param>
        public AnalysisDataManager(string resourcesFolder)
        {
            this.resourcesFolder = resourcesFolder;
            // Ensure the directory exists
            Directory.CreateDirectory(resourcesFolder);
        }

        /// <summary>
        /// Gets the filename for the current date in format dd-MM-yyyy.json
        /// </summary>
        public string GetCurrentDateFilename()
        {
            return $"{DateTime.Now:dd-MM-yyyy}.json";
        }

        /// <summary>
        /// Gets the full path for a given filename
        /// </summary>
        /// <param name="filename">The filename to get the path for</param>
        public string GetFullPath(string filename)
        {
            return Path.Combine(resourcesFolder, filename);
        }

        /// <summary>
        /// Saves analysis data to the current date file, merging with existing data if present.
        /// Prevents duplicate items by checking item names.
        /// </summary>
        /// <param name="jsonData">The JSON data from the item analysis API</param>
        public void SaveAnalysisData(string jsonData)
        {
            if (string.IsNullOrWhiteSpace(jsonData))
            {
                System.Diagnostics.Debug.WriteLine("Empty JSON data, nothing to save");
                return;
            }

            string filename = GetCurrentDateFilename();
            string fullPath = GetFullPath(filename);

            try
            {
                // Try to parse the JSON to verify it's valid
                JsonDocument jsonDoc = null;
                try
                {
                    jsonDoc = JsonDocument.Parse(jsonData);
                    var root = jsonDoc.RootElement;

                    // Check if we have item analysis data to save
                    if (!root.TryGetProperty("itemAnalysisList", out var itemsProperty) ||
                        itemsProperty.ValueKind != JsonValueKind.Array ||
                        itemsProperty.GetArrayLength() == 0)
                    {
                        // No valid data to save
                        System.Diagnostics.Debug.WriteLine("No valid item analysis data to save");
                        return;
                    }

                    // Dictionary to hold items keyed by name for easy duplicate checking
                    Dictionary<string, string> itemsByName = new Dictionary<string, string>();

                    // Process new items
                    foreach (var item in itemsProperty.EnumerateArray())
                    {
                        if (item.TryGetProperty("itemName", out var nameProperty) &&
                            nameProperty.ValueKind == JsonValueKind.String)
                        {
                            string itemName = nameProperty.GetString();

                            // Convert item to JSON string
                            MemoryStream stream = null;
                            Utf8JsonWriter writer = null;
                            try
                            {
                                stream = new MemoryStream();
                                writer = new Utf8JsonWriter(stream);
                                item.WriteTo(writer);
                                writer.Flush();

                                // Add to dictionary
                                itemsByName[itemName] = System.Text.Encoding.UTF8.GetString(stream.ToArray());
                            }
                            finally
                            {
                                if (writer != null) writer.Dispose();
                                if (stream != null) stream.Dispose();
                            }
                        }
                    }

                    System.Diagnostics.Debug.WriteLine($"Processed {itemsByName.Count} new items");

                    // If file exists, add existing items that aren't in the new data
                    if (File.Exists(fullPath))
                    {
                        string existingJson = File.ReadAllText(fullPath);
                        JsonDocument existingDoc = null;
                        try
                        {
                            existingDoc = JsonDocument.Parse(existingJson);

                            if (existingDoc.RootElement.TryGetProperty("itemAnalysisList", out var existingItems) &&
                                existingItems.ValueKind == JsonValueKind.Array)
                            {
                                int existingItemCount = 0;
                                int addedFromExisting = 0;

                                foreach (var item in existingItems.EnumerateArray())
                                {
                                    existingItemCount++;

                                    if (item.TryGetProperty("itemName", out var nameProperty) &&
                                        nameProperty.ValueKind == JsonValueKind.String)
                                    {
                                        string itemName = nameProperty.GetString();

                                        // If this item isn't in our dictionary yet, add it
                                        if (!itemsByName.ContainsKey(itemName))
                                        {
                                            MemoryStream stream = null;
                                            Utf8JsonWriter writer = null;
                                            try
                                            {
                                                stream = new MemoryStream();
                                                writer = new Utf8JsonWriter(stream);
                                                item.WriteTo(writer);
                                                writer.Flush();

                                                itemsByName[itemName] = System.Text.Encoding.UTF8.GetString(stream.ToArray());
                                                addedFromExisting++;
                                            }
                                            finally
                                            {
                                                if (writer != null) writer.Dispose();
                                                if (stream != null) stream.Dispose();
                                            }
                                        }
                                    }
                                }

                                System.Diagnostics.Debug.WriteLine($"File had {existingItemCount} items, added {addedFromExisting} to combined data");
                            }
                        }
                        finally
                        {
                            if (existingDoc != null) existingDoc.Dispose();
                        }
                    }

                    // Create new JSON with all items
                    MemoryStream ms = null;
                    Utf8JsonWriter jsonWriter = null;
                    try
                    {
                        ms = new MemoryStream();
                        jsonWriter = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true });

                        jsonWriter.WriteStartObject();
                        jsonWriter.WritePropertyName("itemAnalysisList");
                        jsonWriter.WriteStartArray();

                        foreach (var itemJson in itemsByName.Values)
                        {
                            // Parse each item JSON and write it
                            JsonDocument itemDoc = null;
                            try
                            {
                                itemDoc = JsonDocument.Parse(itemJson);
                                itemDoc.RootElement.WriteTo(jsonWriter);
                            }
                            finally
                            {
                                if (itemDoc != null) itemDoc.Dispose();
                            }
                        }

                        jsonWriter.WriteEndArray();
                        jsonWriter.WriteEndObject();
                        jsonWriter.Flush();

                        // Write to file
                        File.WriteAllBytes(fullPath, ms.ToArray());
                        System.Diagnostics.Debug.WriteLine($"Saved {itemsByName.Count} items to {fullPath}");
                    }
                    finally
                    {
                        if (jsonWriter != null) jsonWriter.Dispose();
                        if (ms != null) ms.Dispose();
                    }
                }
                finally
                {
                    if (jsonDoc != null) jsonDoc.Dispose();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving analysis data: {ex.Message}");
                // Continue without saving
            }
        }

        /// <summary>
        /// Gets a list of available analysis data files in descending order by date
        /// </summary>
        /// <returns>List of filenames</returns>
        public List<string> GetAvailableFiles()
        {
            try
            {
                // Get all JSON files that match the date format pattern
                var files = Directory.GetFiles(resourcesFolder, "*.json")
                    .Where(f =>
                    {
                        string filename = Path.GetFileNameWithoutExtension(f);
                        // Check if filename matches date format (dd-MM-yyyy)
                        return Regex.IsMatch(filename, @"^\d{2}-\d{2}-\d{4}$");
                    })
                    .Select(Path.GetFileName)
                    .ToList();

                // Sort files by date (most recent first)
                files.Sort((a, b) =>
                {
                    // Extract dates from filenames
                    if (TryParseDateFromFilename(a, out DateTime dateA) &&
                        TryParseDateFromFilename(b, out DateTime dateB))
                    {
                        // Sort descending (most recent first)
                        return dateB.CompareTo(dateA);
                    }

                    // If parsing fails, sort alphabetically
                    return string.Compare(b, a);
                });

                return files;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error getting available files: {ex.Message}");
                return new List<string>();
            }
        }

        /// <summary>
        /// Tries to parse a date from a filename in format dd-MM-yyyy.json
        /// </summary>
        private bool TryParseDateFromFilename(string filename, out DateTime date)
        {
            date = DateTime.MinValue;

            try
            {
                // Remove extension and split by hyphens
                string name = Path.GetFileNameWithoutExtension(filename);
                string[] parts = name.Split('-');

                if (parts.Length == 3 &&
                    int.TryParse(parts[0], out int day) &&
                    int.TryParse(parts[1], out int month) &&
                    int.TryParse(parts[2], out int year))
                {
                    date = new DateTime(year, month, day);
                    return true;
                }
            }
            catch
            {
                // Parse failed
            }

            return false;
        }

        /// <summary>
        /// Loads analysis data from a specific file
        /// </summary>
        /// <param name="filename">The filename to load data from</param>
        /// <returns>The JSON data as a string, or null if the file doesn't exist or can't be read</returns>
        public string LoadAnalysisData(string filename)
        {
            string fullPath = GetFullPath(filename);

            try
            {
                if (File.Exists(fullPath))
                {
                    string json = File.ReadAllText(fullPath);

                    // Verify it's valid JSON before returning
                    JsonDocument doc = null;
                    try
                    {
                        doc = JsonDocument.Parse(json);
                        return json;
                    }
                    finally
                    {
                        if (doc != null) doc.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading analysis data from {filename}: {ex.Message}");
            }

            return null;
        }
    }
}