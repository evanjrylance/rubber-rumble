using System.IO;
using UnityEditor;
using UnityEngine;

namespace Brawler.EditorTools
{
    /// <summary>Import rules for Resources/Audio: music is streamed from disk, effects are ready in memory.</summary>
    public sealed class AudioImportRules : AssetPostprocessor
    {
        const string Root = "Assets/_Project/Resources/" + SoundFiles.Folder + "/";

        public override uint GetVersion() => 1;

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (AudioImporter)assetImporter;
            bool music = SoundFiles.IsMusic(Path.GetFileNameWithoutExtension(assetPath));
            importer.loadInBackground = false;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            // SoundFiles reads the samples of effects, which only works unpacked.
            settings.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.75f;
            settings.preloadAudioData = !music;
            importer.defaultSampleSettings = settings;
        }
    }
}
