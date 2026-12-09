using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;
namespace BBPC.UnityRuntime
{
    [Serializable] public sealed class TutorialDefinition
    {
        public string variant, sid, aid, title, artist, chartResource, chartSha256, audioFile, audioSha256, audioRelativePath;
        public int hp,difficulty,actions,playType,declaredDurationMs;
    }
    [Serializable] public sealed class TutorialManifest { public string version; public TutorialDefinition[] items; }
    public sealed class PreparedTutorial
    {
        public readonly TutorialDefinition Definition;
        public readonly RecoveredBeatmap Chart;
        public readonly AudioClip Audio;
        public PreparedTutorial(TutorialDefinition definition,RecoveredBeatmap chart,AudioClip audio) { Definition=definition;Chart=chart;Audio=audio; }
    }
    public static class RecoveredTutorialContent
    {
        private static string Hash(byte[] bytes) { using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant(); }
        public static TutorialDefinition Definition(string variant)
        {
            if(variant!="normal"&&variant!="fnf")return RecoveredStageContent.LocalDefinition(variant);
            var source=Resources.Load<TextAsset>("Tutorial606/manifest");
            if(source==null)throw new InvalidOperationException("Original tutorial manifest missing");
            var manifest=JsonUtility.FromJson<TutorialManifest>(source.text);
            if(manifest.version!="6.0.6"||manifest.items==null)throw new FormatException("Wrong tutorial manifest");
            return Array.Find(manifest.items,x=>x.variant==variant)??throw new FormatException("Tutorial variant missing");
        }
        public static RecoveredBeatmap ReadChart(TutorialDefinition definition)
        {
            var source=Resources.Load<TextAsset>(definition.chartResource);
            if(source==null || Hash(System.Text.Encoding.UTF8.GetBytes(source.text))!=definition.chartSha256) throw new InvalidDataException("Packaged chart SHA256 mismatch");
            var chart=RecoveredBeatmap.Parse(source.text);
            if(chart.actions.Length!=definition.actions) throw new FormatException("Tutorial action count mismatch");
            return chart;
        }
        public static IEnumerator Prepare(string variant,Action<PreparedTutorial> ready,Action<string> failed,Action<float> progress)
        {
            TutorialDefinition definition=null;RecoveredBeatmap chart=null;string path=null;Exception invalid=null;
            try
            {
                definition=Definition(variant); chart=ReadChart(definition);
                string relative=definition.audioRelativePath;
                if(string.IsNullOrEmpty(relative))relative=definition.variant=="dunk"?"Recovered606/Dunk/"+definition.audioFile:definition.variant=="elastic"?"Recovered606/Elastic/"+definition.audioFile:"Recovered606/Tutorial/"+definition.audioFile;
                path=Path.GetFullPath(Path.Combine(Application.streamingAssetsPath,relative));
                if(!path.StartsWith(Path.GetFullPath(Application.streamingAssetsPath)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new FormatException("Audio path outside packaged content");
                if(Hash(File.ReadAllBytes(path))!=definition.audioSha256) throw new InvalidDataException("Packaged audio SHA256 mismatch");
            }
            catch(Exception error) { invalid=error; }
            if(invalid!=null) { Debug.LogException(invalid);failed(invalid.Message);yield break; }
            yield return PrepareAudio(definition,chart,path,ready,failed,progress);
        }
        internal static IEnumerator PrepareAudio(TutorialDefinition definition,RecoveredBeatmap chart,string path,Action<PreparedTutorial> ready,Action<string> failed,Action<float> progress)
        {
            progress(0);
            // Local file only. No API/CDN request, Android bundle or captured identity is used here.
            using(var request=UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,AudioType.MPEG))
            {
                // Por defecto el clip queda comprimido en memoria (GetContent ya no decodifica el MP3 a PCM en el hilo principal: 954 ms -> <50 ms, sync verificada con botplay). BBPC_AUDIO=pcm vuelve al comportamiento anterior; =stream: streaming.
                string am=Environment.GetEnvironmentVariable("BBPC_AUDIO");var dh=request.downloadHandler as DownloadHandlerAudioClip;
                if(dh!=null){if(am=="stream")dh.streamAudio=true;else if(am!="pcm")dh.compressed=true;}
                var operation=request.SendWebRequest();
                while(!operation.isDone) { progress(Mathf.Clamp(request.downloadProgress,0,0.99f)); yield return null; }
                if(request.result!=UnityWebRequest.Result.Success) { Debug.LogError(request.error);failed(request.error);yield break; }
                long kg=RecoveredHitchDiag.Mark();var audio=DownloadHandlerAudioClip.GetContent(request);RecoveredHitchDiag.Cost("Audio.GetContent",kg);
                if(audio==null || audio.samples<=0 || audio.channels<=0)
                { Debug.LogError("Packaged audio is empty");failed("Packaged audio is empty");yield break; }
                // The original never compares audio length with the chart end (StageJsonParser 0x2CC8168, PlayFinishDuration 0x2D18368; docs/agent-reports/T2,T5).
                RecoveredSoundManager.SaveLatest(path); // SoundManager.SaveLatestSongFilePath (0x2C72CB0)
                progress(1);long kq=RecoveredHitchDiag.Mark();ready(new PreparedTutorial(definition,chart,audio));RecoveredHitchDiag.Cost("Prepare.ready callback (PlayRoom.Open+UI)",kq);
            }
        }
    }
}
