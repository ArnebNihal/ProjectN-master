using System;
using System.Collections.Generic;
using UnityEngine;

namespace DaggerfallWorkshop.Game.Utility
{
    public class EditDistance : IDistance
    {
        private readonly Func<string, string> canonize_string;
        private readonly Func<char, float> insert_cost;
        private readonly Func<char, float> delete_cost;
        private readonly Func<char, char, float> replace_cost;
        private readonly Func<string, int, float> seek_cost;
        private readonly Func<string, int, float> trim_cost;

        private sealed class DictionaryEntry
        {
            public string Canonical;
            public float[] SeekCosts;
            public float[] TrimCosts;
        }

        // key: display string
        private Dictionary<string, DictionaryEntry> dictionary;

        // Reused DP rows to avoid per-candidate array allocations.
        private float[] rowBuffer;
        private float[] futureRowBuffer;

        private class InternalMatchResult : IComparable<InternalMatchResult>
        {
            public readonly string text;
            public readonly float distance;
            public readonly float relevance;

            public InternalMatchResult(string answer, float distance, float relevance)
            {
                this.text = answer;
                this.distance = distance;
                this.relevance = relevance;
            }

            public int CompareTo(InternalMatchResult otherResult)
            {
                if (otherResult == null) return 1;

                int compare = this.relevance.CompareTo(otherResult.relevance);
                if (compare == 0)
                    // Results will be returned in decreasing order
                    compare = string.Compare(otherResult.text, this.text, StringComparison.InvariantCulture);
                return compare;
            }

            public DistanceMatch GetMatchResult()
            {
                return new DistanceMatch(text, relevance);
            }
        }

        public EditDistance(Func<string, string> canonize_string,
                            Func<char, float> insert_cost,
                            Func<char, float> delete_cost,
                            Func<char, char, float> replace_cost,
                            Func<string, int, float> seek_cost,
                            Func<string, int, float> trim_cost
                            )
        {
            this.canonize_string = canonize_string;
            this.insert_cost = insert_cost;
            this.delete_cost = delete_cost;
            this.replace_cost = replace_cost;
            this.seek_cost = seek_cost;
            this.trim_cost = trim_cost;
        }

        public void SetDictionary(String[] dictionary)
        {
            if (dictionary == null)
            {
                this.dictionary = new Dictionary<string, DictionaryEntry>();
                return;
            }
            this.dictionary = new Dictionary<string, DictionaryEntry>(dictionary.Length);
            foreach (string s in dictionary)
            {
                if (s == null)
                    continue;
                DictionaryEntry entry = CreateDictionaryEntry(s);
                // Silently deduplicates keys, whereas Add() would throw an exception
                this.dictionary[s] = entry;
            }
        }

        public void SetDictionary(List<String> dictionary)
        {
            if (dictionary == null)
            {
                this.dictionary = new Dictionary<string, DictionaryEntry>();
                return;
            }
            this.dictionary = new Dictionary<string, DictionaryEntry>(dictionary.Count);
            foreach (string s in dictionary)
            {
                if (s == null)
                    continue;
                DictionaryEntry entry = CreateDictionaryEntry(s);
                // Silently deduplicates keys, whereas Add() would throw an exception
                this.dictionary[s] = entry;
            }
        }

        private DictionaryEntry CreateDictionaryEntry(string s)
        {
            string canonical = canonize_string(s);
            DictionaryEntry entry = new DictionaryEntry();
            entry.Canonical = canonical;
            entry.SeekCosts = ComputeSeekCosts(canonical);
            entry.TrimCosts = ComputeTrimCosts(canonical);
            return entry;
        }

        protected virtual float[] ComputeSeekCosts(string canonical)
        {
            float[] costs = new float[canonical.Length + 1];
            for (int j = 0; j <= canonical.Length; j++)
                costs[j] = seek_cost(canonical, j);
            return costs;
        }

        protected virtual float[] ComputeTrimCosts(string canonical)
        {
            float[] costs = new float[canonical.Length + 1];
            for (int j = 0; j <= canonical.Length; j++)
                costs[j] = trim_cost(canonical, j);
            return costs;
        }

        public float GetDistance(string s1, string s2, float upperBound = float.PositiveInfinity)
        {
            float[] seekCosts = new float[s2.Length + 1];
            float[] trimCosts = new float[s2.Length + 1];
            for (int j = 0; j <= s2.Length; j++)
            {
                seekCosts[j] = seek_cost(s2, j);
                trimCosts[j] = trim_cost(s2, j);
            }
            return GetDistance(s1, s2, seekCosts, trimCosts, upperBound);
        }

        private float GetDistance(string s1, string s2, float[] seekCosts, float[] trimCosts, float upperBound)
        {
            int l1 = s1.Length;
            int l2 = s2.Length;

            if (rowBuffer == null || rowBuffer.Length < l2 + 1)
            {
                int capacity = Math.Max(l2 + 1, 64);
                rowBuffer = new float[capacity];
                futureRowBuffer = new float[capacity];
            }

            float[] row = rowBuffer;
            float[] future_row = futureRowBuffer;

            for (int j = 0; j <= l2; j++)
                row[j] = seekCosts[j];

            // row[j] is the distance between the empty string (0th prefix of s1) and the jth prefix of s2

            for (int i = 0; i < l1; i++)
            {
                // row[j] is the distance between the ith prefix of s1 and the jth prefix of s2
                // future_row[j] should be the distance between the (i+1)th prefix of s1 and the jth prefix of s2

                // found_lesser: Is any cost in future_row[] lesser than upperBound?
                bool found_lesser = float.IsInfinity(upperBound);

                // j = 0, only available transition is deleting ith character of s1
                future_row[0] = row[0] + delete_cost(s1[i]);
                if (!found_lesser && future_row[0] <= upperBound)
                    found_lesser = true;

                for (int j1 = 0; j1 < l2; j1++) // j = j1 + 1
                {
                    if (s1[i] == s2[j1])
                        // Fast path: characters match, no extra cost
                        future_row[j1 + 1] = row[j1];
                    else
                    {
                        // Pick the cost of the cheapest transition available
                        future_row[j1 + 1] = Math.Min(
                                              Math.Min(row[j1 + 1] + delete_cost(s1[i]),
                                                       future_row[j1] + insert_cost(s2[j1])), 
                                              row[j1] + replace_cost(s1[i], s2[j1]));
                    }
                    if (!found_lesser && future_row[j1 + 1] <= upperBound)
                        found_lesser = true;
                }
                if (!found_lesser)
                    // Asuming all costs are positive, if no cost in future_row[] is lesser than upperBound, 
                    // then final result won't be either
                    return float.PositiveInfinity;

                float[] temp = row;
                row = future_row;
                future_row = temp;
            }

            // row[j] is the distance between s1 (l1th prefix of s1) and the jth prefix of s2

            float min = float.MaxValue;
            for (int j = 0; j <= l2; j++)
            {
                float cost = row[j] + trimCosts[j];
                if (cost < min)
                    min = cost;
            }

            rowBuffer = row;
            futureRowBuffer = future_row;
            return min;
        }

        // Standard PriorityQueue, aka Heap datastructure
        private class PriorityQueue<T> where T : IComparable<T>
        {
            private List<T> data;

            public PriorityQueue()
            {
                this.data = new List<T>();
            }

            public void Enqueue(T item)
            {
                data.Add(item);
                int child_index = data.Count - 1;
                while (child_index > 0)
                {
                    int parent_index = (child_index - 1) / 2;
                    if (data[child_index].CompareTo(data[parent_index]) >= 0) 
                        break;
                    T tmp = data[child_index]; 
                    data[child_index] = data[parent_index]; 
                    data[parent_index] = tmp;
                    child_index = parent_index;
                }
            }

            public T Dequeue()
            {
                if (data.Count == 0)
                    throw new InvalidOperationException("PriorityQueue is empty");

                int last_index = data.Count - 1;
                T front_item = data[0];
                data[0] = data[last_index];
                data.RemoveAt(last_index);

                --last_index;
                int parent_index = 0;
                while (true)
                {
                    int left_child_index = parent_index * 2 + 1;
                    if (left_child_index > last_index) 
                        break;
                    int right_child_index = left_child_index + 1;
                    if (right_child_index <= last_index && data[right_child_index].CompareTo(data[left_child_index]) < 0)
                        left_child_index = right_child_index;
                    if (data[parent_index].CompareTo(data[left_child_index]) <= 0) 
                        break;
                    T tmp = data[parent_index]; 
                    data[parent_index] = data[left_child_index]; 
                    data[left_child_index] = tmp;
                    parent_index = left_child_index;
                }
                return front_item;
            }

            public T Peek()
            {
                if (data.Count == 0)
                    throw new InvalidOperationException("PriorityQueue is empty");

                return data[0];
            }

            public int Count()
            {
                return data.Count;
            }
        }

        private static float GetRelevance(float distance)
        {
            const float RelevanceDrop = 0.1f; // How fast relevance drops with distance
            return Mathf.Exp(-RelevanceDrop * distance);
        }

        public DistanceMatch[] FindBestMatches(string needle, int ntop)
        {
            if (dictionary == null || dictionary.Count == 0)
                return new DistanceMatch[0];

            string canonized_needle = canonize_string(needle);
            PriorityQueue<InternalMatchResult> kept = new PriorityQueue<InternalMatchResult>();
            float worseKeptDistance = float.PositiveInfinity;
            foreach (KeyValuePair<string, DictionaryEntry> kv in dictionary)
            {
                DictionaryEntry entry = kv.Value;
                float answer_distance = GetDistance(canonized_needle, entry.Canonical, entry.SeekCosts, entry.TrimCosts, worseKeptDistance);
                if (answer_distance < worseKeptDistance)
                {
                    kept.Enqueue(new InternalMatchResult(kv.Key, answer_distance, GetRelevance(answer_distance)));
                    // start dropping results?
                    if (kept.Count() > ntop)
                    {
                        kept.Dequeue();
                        worseKeptDistance = kept.Peek().distance;
                    }
                }
            }

            // Dump the heap in reverse order so highest relevances are at the beginning of results
            DistanceMatch[] result = new DistanceMatch[kept.Count()];
            for (int i = kept.Count(); i-- > 0; )
                result[i] = kept.Dequeue().GetMatchResult();
            return result;
        }
    }
}
