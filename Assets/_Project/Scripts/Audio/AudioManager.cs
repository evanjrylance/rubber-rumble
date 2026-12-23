using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// All sound. Lives across scenes and plays through a fixed set of voices. Clips are recordings (SoundFiles); what has
    /// no recording is made on a worker thread after start (SoundBank, MusicComposer). A mixer asset cannot be made from code, so the groups
    /// (master, music, effects) are plain volume factors.
    /// </summary>
    [DisallowMultipleComponent]
    public class AudioManager : MonoBehaviour, IFighterMotionListener
    {
        const int VoiceCount = 22, FlatCount = 5;
        const float FadeSeconds = 0.7f;
        const float VoiceGap = 0.35f; // seconds between two cries, so a brawl does not turn into a choir

        /// <summary>A clip fresh from the worker, waiting for the main thread.</summary>
        struct Rendered
        {
            public float[] Samples;
            public int Sound, Variation, Track; // Track -1 = effect
        }

        sealed class Voice
        {
            public AudioSource Source;
            public Sfx Sound;
            public int Priority;
            public float Volume, Pitch, Started;
        }

        static AudioManager instance;
        static bool quitting;

        readonly object gate = new object();
        readonly Queue<Rendered> finished = new Queue<Rendered>();
        volatile bool stopWorker;
        volatile string wantedTrack; // rendered before the other tracks

        AudioClip[][] clips;
        bool[] recorded;        // by sound; the worker leaves these out
        bool[] recordedTrack;
        int nextPrepared;
        float lastCry = -10f;
        int[] lastVariation;
        float[] lastPlayed;
        readonly Voice[] voices = new Voice[VoiceCount];
        readonly Voice[] flat = new Voice[FlatCount];
        readonly AudioClip[] tracks = new AudioClip[MusicComposer.Tracks.Length];
        readonly float[] trackVolume = new float[MusicComposer.Tracks.Length];
        readonly AudioSource[] music = new AudioSource[2];
        readonly float[] musicLevel = new float[2], musicVolume = new float[2];
        readonly AudioSource[] loops = new AudioSource[2];
        readonly Sfx[] loopSound = new Sfx[2];
        readonly float[] loopLevel = new float[2];

        FighterMotionWatch watch;
        ArenaRuntime arena;
        MatchManager match;
        ArenaId arenaId;
        bool inArena, paused;
        int currentMusic, wantedMusic = -1;
        float effectsGain = 1f, musicGain = 1f, slow, lastKO = -10f;

        /// <summary>Creates the manager on first use. In an arena it also starts that arena's music and background sound.</summary>
        public static void Ensure()
        {
            if (quitting || !Application.isPlaying) return;
            if (instance == null)
            {
                var go = new GameObject("Audio");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<AudioManager>();
            }
            instance.EnterScene();
        }

        /// <summary>A 2D sound for menus and announcements: ui_move, ui_click, ui_back, count, fight, round_win, match_win.</summary>
        public static void PlayUI(string sound)
        {
            Touch();
            if (instance == null) return;
            switch (sound)
            {
                case "ui_move": instance.PlayFlat(Sfx.UiMove); break;
                case "ui_click": instance.PlayFlat(Sfx.UiClick); break;
                case "ui_back": instance.PlayFlat(Sfx.UiBack); break;
                case "count": instance.PlayFlat(Sfx.Count); break;
                case "fight": instance.PlayFlat(Sfx.Fight); break;
                case "round_win": instance.PlayFlat(Sfx.RoundWin); break;
                case "match_win": instance.PlayFlat(Sfx.MatchWin); break;
                default: Debug.LogWarning("AudioManager has no UI sound '" + sound + "'."); break;
            }
        }

        /// <summary>menu, rooftop, ring, crane, or null for silence. Starts as soon as the track is ready.</summary>
        public static void PlayMusic(string track)
        {
            Touch();
            if (instance == null) return;
            instance.wantedMusic = track == null ? -1 : Array.IndexOf(MusicComposer.Tracks, track);
            if (track != null) instance.wantedTrack = track;
        }

        static void Touch()
        {
            if (instance == null) Ensure();
        }

        // ------------------------------------------------------------------ life

        void Awake()
        {
            clips = new AudioClip[SoundBank.Count][];
            lastVariation = new int[SoundBank.Count];
            lastPlayed = new float[SoundBank.Count];
            recorded = new bool[SoundBank.Count];
            recordedTrack = new bool[tracks.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                recorded[i] = SoundFiles.Recordings((Sfx)i).Count > 0;
                clips[i] = new AudioClip[recorded[i] ? 0 : SoundBank.Spec((Sfx)i).Variations];
                lastPlayed[i] = -100f;
            }
            for (int i = 0; i < tracks.Length; i++)
            {
                tracks[i] = SoundFiles.Song(MusicComposer.Tracks[i], out trackVolume[i]);
                recordedTrack[i] = tracks[i] != null;
            }
            for (int i = 0; i < voices.Length; i++) voices[i] = new Voice { Source = NewSource("Voice", true) };
            for (int i = 0; i < flat.Length; i++) flat[i] = new Voice { Source = NewSource("Voice 2D", false) };
            for (int i = 0; i < 2; i++)
            {
                music[i] = NewSource("Music", false);
                loops[i] = NewSource("Background", false);
                music[i].loop = loops[i].loop = true;
                music[i].priority = loops[i].priority = 0;
            }
            watch = new FighterMotionWatch(this);
            ReadSettings();
            wantedTrack = "menu";
            if (Application.platform == RuntimePlatform.WebGLPlayer) StartCoroutine(RenderInTurns()); // a web page has no threads
            else new Thread(RenderAll) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Sound synthesis" }.Start();
        }

        AudioSource NewSource(string label, bool spatial)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = spatial ? 0.75f : 0f;
            source.spread = 50f;
            source.rolloffMode = AudioRolloffMode.Linear; // the camera is always some way off, so fade gently
            source.minDistance = 9f;
            source.maxDistance = 50f;
            return source;
        }

        void OnEnable()
        {
            GameSettings.Changed += ReadSettings;
            CombatEvents.OnStrikeHit += Struck;
            CombatEvents.OnKO += Knockout;
            CombatEvents.OnHeavyKO += HeavyKnockout;
            CombatEvents.OnWakeUp += WokeUp;
            CombatEvents.OnGrab += Grabbed;
            CombatEvents.OnThrow += Thrown;
            GameEvents.OnItemHit += ItemStruck;
            GameEvents.OnItemBroken += ItemBroke;
            GameEvents.OnFighterEliminated += Eliminated;
            GameEvents.OnArenaCue += Cue;
            GameEvents.OnTaunt += Taunted;
        }

        void OnDisable()
        {
            GameSettings.Changed -= ReadSettings;
            CombatEvents.OnStrikeHit -= Struck;
            CombatEvents.OnKO -= Knockout;
            CombatEvents.OnHeavyKO -= HeavyKnockout;
            CombatEvents.OnWakeUp -= WokeUp;
            CombatEvents.OnGrab -= Grabbed;
            CombatEvents.OnThrow -= Thrown;
            GameEvents.OnItemHit -= ItemStruck;
            GameEvents.OnItemBroken -= ItemBroke;
            GameEvents.OnFighterEliminated -= Eliminated;
            GameEvents.OnArenaCue -= Cue;
            GameEvents.OnTaunt -= Taunted;
            Bind(null);
        }

        void OnDestroy()
        {
            stopWorker = true;
            if (instance == this) instance = null;
        }

        void OnApplicationQuit() => quitting = stopWorker = true;

        void ReadSettings()
        {
            // Squared, because loudness is not linear.
            float master = GameSettings.MasterVolume * GameSettings.MasterVolume;
            effectsGain = master * GameSettings.EffectsVolume * GameSettings.EffectsVolume * 1.4f;
            musicGain = master * GameSettings.MusicVolume * GameSettings.MusicVolume * 1.5f;
        }

        // ------------------------------------------------------------------ making the clips

        /// <summary>Worker thread: menu sounds, the wanted track, all effects, the other tracks. Touches no Unity object.</summary>
        void RenderAll()
        {
            try
            {
                int menuSounds = (int)Sfx.PunchLight;
                for (int i = 0; i < menuSounds; i++) RenderSound(i);
                var made = (bool[])recordedTrack.Clone();
                RenderTrack(made, wantedTrack);
                for (int i = menuSounds; i < SoundBank.Count; i++) RenderSound(i);
                for (int i = 0; i < made.Length && !stopWorker; i++)
                {
                    RenderTrack(made, wantedTrack);
                    RenderTrack(made, MusicComposer.Tracks[i]);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e); // allowed from any thread
            }
        }

        /// <summary>Without threads: one missing sound per frame, music only when there is no recording.</summary>
        IEnumerator RenderInTurns()
        {
            for (int i = 0; i < SoundBank.Count; i++)
            {
                if (recorded[i]) continue;
                yield return null;
                RenderSound(i);
            }
            var made = (bool[])recordedTrack.Clone();
            for (int i = 0; i < made.Length; i++)
            {
                yield return null;
                RenderTrack(made, MusicComposer.Tracks[i]);
            }
        }

        void RenderSound(int sound)
        {
            if (recorded[sound]) return;
            for (int v = 0; v < SoundBank.Spec((Sfx)sound).Variations && !stopWorker; v++)
                Hand(new Rendered { Samples = SoundBank.Render((Sfx)sound, v), Sound = sound, Variation = v, Track = -1 });
        }

        void RenderTrack(bool[] made, string track)
        {
            int index = Array.IndexOf(MusicComposer.Tracks, track);
            if (index < 0 || made[index] || stopWorker) return;
            made[index] = true;
            Hand(new Rendered { Samples = MusicComposer.Render(track), Track = index });
        }

        void Hand(Rendered result)
        {
            lock (gate) finished.Enqueue(result);
        }

        /// <summary>Main thread: a few finished clips per frame.</summary>
        void CollectClips()
        {
            for (int n = 0; n < 4; n++)
            {
                Rendered next;
                lock (gate)
                {
                    if (finished.Count == 0) return;
                    next = finished.Dequeue();
                }
                if (next.Track >= 0)
                {
                    tracks[next.Track] = MakeClip("Music " + MusicComposer.Tracks[next.Track], next.Samples, 2, MusicComposer.Rate);
                    return; // long ones alone in their frame
                }
                clips[next.Sound][next.Variation] = MakeClip(((Sfx)next.Sound).ToString(), next.Samples, 1, SoundBank.Rate);
            }
        }

        /// <summary>One sound per frame gets its recordings, the menu sounds first.</summary>
        void PrepareNext()
        {
            while (nextPrepared < recorded.Length && !recorded[nextPrepared]) nextPrepared++;
            if (nextPrepared >= recorded.Length) return;
            var sound = (Sfx)nextPrepared;
            // A web page decodes its sounds in the background.
            foreach (AudioClip raw in SoundFiles.Recordings(sound))
                if (raw.loadState == AudioDataLoadState.Loading) return;
            var ready = new List<AudioClip>();
            foreach (AudioClip raw in SoundFiles.Recordings(sound))
            {
                AudioClip clip = SoundFiles.Prepare(sound, raw);
                if (clip == null && Application.platform == RuntimePlatform.WebGLPlayer) clip = raw; // unpolished is better than silent
                if (clip != null) ready.Add(clip);
            }
            if (ready.Count == 0) Debug.LogWarning("The recordings of " + sound + " cannot be read. Reimport Resources/Audio.");
            clips[nextPrepared++] = ready.ToArray();
        }

        static AudioClip MakeClip(string name, float[] samples, int channels, int rate)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length / channels, channels, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            CollectClips();
            PrepareNext();
            EnterScene();
            if (match != MatchManager.Current) Bind(MatchManager.Current);
            FollowTime();
            if (inArena) watch.Tick(Time.deltaTime);
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            UpdateMusic(dt);
            UpdateLoops(dt);
        }

        /// <summary>Pause silences the fight; slow motion lowers its pitch.</summary>
        void FollowTime()
        {
            bool nowPaused = Time.timeScale == 0f;
            if (nowPaused != paused)
            {
                paused = nowPaused;
                for (int i = 0; i < voices.Length; i++)
                    if (paused) voices[i].Source.Pause();
                    else voices[i].Source.UnPause();
            }
            float amount = SlowMotionDirector.Amount;
            if (amount == slow) return;
            if (slow == 0f && amount > 0f) PlayFlat(Sfx.SlowDown);
            slow = amount;
            for (int i = 0; i < voices.Length; i++) voices[i].Source.pitch = voices[i].Pitch * SlowPitch;
        }

        float SlowPitch => 1f - 0.3f * slow;

        /// <summary>Notices a new arena, or that the old one is gone.</summary>
        void EnterScene()
        {
            if (arena == ArenaRuntime.Current && (arena != null || !inArena)) return;
            arena = ArenaRuntime.Current;
            inArena = arena != null;
            loopLevel[0] = loopLevel[1] = 0f;
            if (!inArena) return;
            arenaId = arena.Definition != null ? arena.Definition.ArenaId : MatchSetup.Current.Arena;
            switch (arenaId)
            {
                case ArenaId.Rooftop: Background(Sfx.WindLoop, 1f, Sfx.CrowdLoop, 0.25f); PlayMusic("rooftop"); break;
                case ArenaId.OctagonRing: Background(Sfx.CrowdLoop, 1f, Sfx.WindLoop, 0f); PlayMusic("ring"); break;
                default: Background(Sfx.CraneLoop, 0.8f, Sfx.WindLoop, 1f); PlayMusic("crane"); break;
            }
        }

        void Background(Sfx first, float level, Sfx second, float secondLevel)
        {
            loops[0].Stop();
            loops[1].Stop();
            loopSound[0] = first;
            loopSound[1] = second;
            loopLevel[0] = level;
            loopLevel[1] = secondLevel;
        }

        void UpdateMusic(float dt)
        {
            AudioClip wanted = wantedMusic >= 0 ? tracks[wantedMusic] : null;
            if (wanted != null && music[currentMusic].clip != wanted)
            {
                currentMusic = 1 - currentMusic;
                music[currentMusic].clip = wanted;
                musicLevel[currentMusic] = 0f;
                musicVolume[currentMusic] = trackVolume[wantedMusic];
                music[currentMusic].Play();
            }
            float duck = (1f - 0.65f * slow) * (paused ? 0.4f : 1f);
            for (int i = 0; i < 2; i++)
            {
                bool on = i == currentMusic && wanted != null;
                musicLevel[i] = Mathf.MoveTowards(musicLevel[i], on ? 1f : 0f, dt / FadeSeconds);
                if (music[i].clip == null) continue;
                music[i].volume = Mathf.Clamp01(musicLevel[i] * musicVolume[i] * musicGain * duck);
                music[i].pitch = 1f - 0.12f * slow;
                if (musicLevel[i] > 0f) continue;
                music[i].Stop();
                music[i].clip = null;
            }
        }

        void UpdateLoops(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                AudioClip[] made = clips[(int)loopSound[i]];
                AudioClip clip = made.Length > 0 ? made[0] : null;
                float goal = loopLevel[i] > 0f && SoundBank.IsLoop(loopSound[i]) ? loopLevel[i] * SoundBank.Spec(loopSound[i]).Volume * effectsGain * (paused ? 0f : 1f) : 0f;
                if (loopSound[i] == Sfx.WindLoop && arena != null) goal *= 1f + Mathf.Min(arena.Wind.magnitude * 0.25f, 2f);
                if (goal > 0f && clip != null && !loops[i].isPlaying)
                {
                    loops[i].clip = clip;
                    loops[i].volume = 0f;
                    loops[i].Play();
                }
                if (!loops[i].isPlaying) continue;
                loops[i].volume = Mathf.MoveTowards(loops[i].volume, Mathf.Clamp01(goal), dt * 0.6f);
                if (goal <= 0f && loops[i].volume <= 0f && !paused) loops[i].Stop();
            }
        }

        // ------------------------------------------------------------------ voices

        /// <summary>A sound in the arena. Dropped when too many more important ones are playing.</summary>
        public void Play(Sfx sound, Vector3 point, float volume = 1f, float pitch = 1f)
        {
            if (paused) return;
            Voice voice = Claim(voices, sound);
            if (voice == null) return;
            voice.Source.transform.position = point;
            Begin(voice, sound, volume, pitch, SlowPitch);
        }

        /// <summary>The same loudness everywhere: menus, crowd, announcements.</summary>
        public void PlayFlat(Sfx sound, float volume = 1f, float pitch = 1f)
        {
            Voice voice = Claim(flat, sound);
            if (voice != null) Begin(voice, sound, volume, pitch, 1f);
        }

        Voice Claim(Voice[] pool, Sfx sound)
        {
            SfxSpec spec = SoundBank.Spec(sound);
            float now = Time.unscaledTime;
            if (now - lastPlayed[(int)sound] < spec.MinInterval) return null;

            Voice free = null, same = null, weakest = null;
            int sameCount = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                Voice v = pool[i];
                if (!v.Source.isPlaying)
                {
                    if (free == null) free = v;
                    continue;
                }
                if (v.Sound == sound)
                {
                    sameCount++;
                    if (same == null || v.Started < same.Started) same = v;
                }
                if (weakest == null || v.Priority < weakest.Priority || (v.Priority == weakest.Priority && v.Started < weakest.Started)) weakest = v;
            }
            Voice chosen = sameCount >= spec.MaxVoices ? same : free ?? (weakest != null && weakest.Priority <= spec.Priority ? weakest : null);
            if (chosen != null) lastPlayed[(int)sound] = now;
            return chosen;
        }

        void Begin(Voice voice, Sfx sound, float volume, float pitch, float timePitch)
        {
            AudioClip clip = Pick(sound);
            if (clip == null) return; // not ready yet
            SfxSpec spec = SoundBank.Spec(sound);
            voice.Sound = sound;
            voice.Priority = spec.Priority;
            voice.Started = Time.unscaledTime;
            voice.Volume = volume;
            voice.Pitch = pitch * (1f + UnityEngine.Random.Range(-spec.PitchSpread, spec.PitchSpread));
            voice.Source.Stop();
            voice.Source.clip = clip;
            voice.Source.volume = Mathf.Clamp01(spec.Volume * volume * effectsGain);
            voice.Source.pitch = voice.Pitch * timePitch;
            voice.Source.Play();
        }

        /// <summary>Never the same version twice in a row.</summary>
        AudioClip Pick(Sfx sound)
        {
            AudioClip[] set = clips[(int)sound];
            if (set.Length == 0) return null;
            int next = set.Length < 2 ? 0 : (lastVariation[(int)sound] + UnityEngine.Random.Range(1, set.Length)) % set.Length;
            lastVariation[(int)sound] = next;
            return set[next];
        }

        // ------------------------------------------------------------------ the match

        void Bind(MatchManager next)
        {
            if (match is object)
            {
                match.CountdownTick -= CountedDown;
                match.RoundEnded -= RoundEnded;
                match.MatchEnded -= MatchEnded;
                match.SuddenDeathStarted -= SuddenDeath;
            }
            match = next;
            if (match == null) return;
            match.CountdownTick += CountedDown;
            match.RoundEnded += RoundEnded;
            match.MatchEnded += MatchEnded;
            match.SuddenDeathStarted += SuddenDeath;
            if (match.Phase == MatchPhase.Countdown) CountedDown(match.CountdownNumber); // the first number came before this frame
        }

        // A second request for the same announcement (from the HUD) falls into its minimum interval and is dropped.
        void CountedDown(int number) => PlayFlat(number > 0 ? Sfx.Count : Sfx.Fight);

        void RoundEnded(MatchEntrant winner)
        {
            if (winner != null) PlayFlat(Sfx.RoundWin);
            Crowd(winner != null ? Sfx.Cheer : Sfx.Gasp, 1f);
        }

        void MatchEnded(MatchEntrant winner)
        {
            PlayFlat(Sfx.MatchWin);
            Crowd(Sfx.Cheer, 1.2f);
        }

        void SuddenDeath() => PlayFlat(Sfx.Buzzer);

        // ------------------------------------------------------------------ the fight

        /// <summary>Big ones grunt low, small ones squeak.</summary>
        static float VoicePitch(FighterCombat fighter)
        {
            if (fighter == null || !fighter.TryGetComponent(out CharacterLook look)) return 1f;
            switch (look.Character)
            {
                case CharacterId.ElLuchador: return 0.92f;
                case CharacterId.ChefSlam: return 0.82f;
                case CharacterId.GrannyKnuckles: return 1.35f;
                case CharacterId.CaptainQuack: return 1.55f;
                case CharacterId.SirBonk: return 0.88f;
                case CharacterId.DiscoDan: return 1.08f;
                case CharacterId.ProfessorPow: return 1.2f;
                case CharacterId.BigfootBob: return 0.68f;
                case CharacterId.NinjaNoodle: return 1.28f;
                default: return 0.75f; // RoboRuckus
            }
        }

        static Vector3 HeadOf(FighterCombat fighter) => fighter.Rig.Bone(BoneId.Head).position;

        /// <summary>The audience reacts, loudest in the ring.</summary>
        void Crowd(Sfx sound, float volume) => PlayFlat(sound, volume * (arenaId == ArenaId.OctagonRing ? 1f : 0.45f));

        void Struck(HitInfo hit)
        {
            if (hit.Blocked)
            {
                Play(Sfx.Block, hit.Point, Mathf.Lerp(0.7f, 1f, hit.Damage / 12f));
                return;
            }
            float power = Mathf.Clamp01(hit.Damage / 30f);
            StrikeKind kind = hit.Strike != null ? hit.Strike.Kind : StrikeKind.FrontKick;
            if (kind == StrikeKind.Headbutt || (hit.Bone == BoneId.Head && hit.Damage > 22f)) Play(Sfx.Bonk, hit.Point, 0.8f + 0.2f * power);
            if (hit.Damage >= 9f) Play(Sfx.PunchHeavy, hit.Point, Mathf.Lerp(0.65f, 1f, power), Mathf.Lerp(1.12f, 0.88f, power));
            else
            {
                Play(Sfx.PunchLight, hit.Point, Mathf.Lerp(0.8f, 1f, power * 3f));
                if (kind == StrikeKind.Jab && hit.Bone == BoneId.Head) Play(Sfx.Slap, hit.Point, 0.6f);
            }
            if (hit.Target == null || hit.CausedKO) return;
            if (hit.Damage >= 14f) Cry(Sfx.Yelp, hit.Target, 0.9f);
            else if (UnityEngine.Random.value < 0.35f) Cry(Sfx.Grunt, hit.Target, 0.9f);
        }

        void Cry(Sfx sound, FighterCombat fighter, float volume)
        {
            if (Time.unscaledTime - lastCry < VoiceGap) return;
            lastCry = Time.unscaledTime;
            Play(sound, HeadOf(fighter), volume, VoicePitch(fighter));
        }

        void Knockout(FighterCombat fighter, float seconds)
        {
            lastKO = Time.unscaledTime;
            if (fighter != null) Play(Sfx.KOWhistle, HeadOf(fighter), 1f, Mathf.Lerp(1f, VoicePitch(fighter), 0.4f));
        }

        void HeavyKnockout(HitInfo hit) => Crowd(Sfx.Gasp, 1f);

        void WokeUp(FighterCombat fighter)
        {
            if (fighter != null) Play(Sfx.WakeUp, HeadOf(fighter), 0.8f, VoicePitch(fighter));
        }

        void Grabbed(FighterCombat fighter, Rigidbody body)
        {
            if (fighter != null) Play(Sfx.GrabSqueak, fighter.Rig.Bone(BoneId.Chest).position, body != null ? 1f : 0.6f);
        }

        void Thrown(ThrowInfo info)
        {
            if (info.Target == null) return;
            Play(Sfx.Throw, HeadOf(info.Target), info.Suplex ? 1f : 0.9f);
            Cry(Sfx.Yelp, info.Target, 1f);
        }

        void ItemStruck(ItemHit hit)
        {
            float volume = hit.Target != null ? Mathf.Lerp(0.75f, 1f, hit.Damage / 25f) : Mathf.Lerp(0.15f, 0.6f, hit.Impulse / 60f);
            Play(SoundOf(hit.Item, out float pitch), hit.Point, volume, pitch);
            if (hit.Target == null) return;
            if (hit.Damage >= 9f) Play(Sfx.PunchHeavy, hit.Point, 0.75f);
            Cry(Sfx.Yelp, hit.Target, 0.9f);
        }

        static Sfx SoundOf(ItemId item, out float pitch)
        {
            pitch = 1f;
            switch (item)
            {
                case ItemId.TrashCan: pitch = 0.8f; return Sfx.Clang;
                case ItemId.SteelPipe: pitch = 1.35f; return Sfx.Clang;
                case ItemId.LawnChair: pitch = 1.2f; return Sfx.Clang;
                case ItemId.FoldingChair: return Sfx.Clang;
                case ItemId.Toolbox: pitch = 0.9f; return Sfx.Clang;
                case ItemId.Sledgehammer: pitch = 0.65f; return Sfx.Clang;
                case ItemId.RingBell: return Sfx.Bell;
                case ItemId.SpitBucket: pitch = 1.1f; return Sfx.Clang;
                case ItemId.ChampionshipBelt: return Sfx.Slap;
                case ItemId.TrafficCone: return Sfx.Rubber;
                case ItemId.BrickStack: pitch = 0.75f; return Sfx.Wood;
                default: return Sfx.Wood;
            }
        }

        void ItemBroke(ItemId item, Vector3 point) =>
            Play(item == ItemId.WoodPlank || item == ItemId.LawnChair ? Sfx.WoodCrack : Sfx.ItemBreak, point, 1f);

        void Eliminated(FighterCombat fighter, FighterCombat attacker, Vector3 exit)
        {
            Play(Sfx.Boom, exit);
            if (fighter != null) Play(Sfx.Scream, exit, 1f, VoicePitch(fighter));
            Crowd(Sfx.Cheer, 1f);
        }

        void Taunted(FighterCombat fighter)
        {
            if (fighter != null) Play(Sfx.Laugh, HeadOf(fighter), 1f, VoicePitch(fighter));
        }

        void Cue(string cue, Vector3 point, float strength)
        {
            float volume = Mathf.Lerp(0.5f, 1f, strength);
            switch (cue)
            {
                case "wind_warn": Play(Sfx.WindGust, point, 0.4f * volume, 1.3f); break;
                case "wind": Play(Sfx.WindGust, point, volume); break;
                case "glass_crack": Play(Sfx.GlassCrack, point, volume); break;
                case "glass_break": Play(Sfx.Glass, point, volume); break;
                case "rail_break": Play(Sfx.Clang, point, volume, 0.75f); Play(Sfx.WoodCrack, point, volume); break;
                case "rope_bounce": Play(Sfx.RopeBoing, point, volume); break;
                case "rope_break": Play(Sfx.RopeSnap, point, volume); break;
                case "bell": Play(Sfx.Bell, point, volume); break;
                case "shockwave_warn": Play(Sfx.Buzzer, point, volume); break;
                case "shockwave": Play(Sfx.Shockwave, point, volume); Crowd(Sfx.Cheer, 0.8f); break;
                case "beam_warn": Play(Sfx.Warning, point, volume); Play(Sfx.BeamSwing, point, volume); break;
                case "beam_hit": Play(Sfx.Clang, point, volume, 0.5f); Play(Sfx.PunchHeavy, point, volume, 0.8f); break;
                case "plank_crack": Play(Sfx.WoodCrack, point, 0.6f * volume, 1.2f); break;
                case "plank_fall": Play(Sfx.WoodCrack, point, volume, 0.85f); break;
                case "splash": Play(Sfx.Splash, point, volume); break;
                case "slip": Play(Sfx.Slip, point, volume); break;
            }
        }

        // ------------------------------------------------------------------ movement

        void IFighterMotionListener.FighterLanded(FighterCombat fighter, Vector3 floor, float speed) =>
            Play(Sfx.Land, floor, Mathf.Clamp(speed / 5f, 0.3f, 1f));

        void IFighterMotionListener.FighterSlammed(FighterCombat fighter, Vector3 point, float speed)
        {
            // The knockout whistle ends with its own thud.
            if (Time.unscaledTime - lastKO > 0.1f) Play(Sfx.BodyFall, point, Mathf.Clamp(speed / 6f, 0.4f, 1f));
        }

        void IFighterMotionListener.FighterStepped(FighterCombat fighter, Vector3 floor, float speed) =>
            Play(Sfx.Step, floor, Mathf.Clamp(speed / 4f, 0.4f, 1f));

        void IFighterMotionListener.FighterSwung(FighterCombat fighter, StrikeDataSO strike) =>
            Play(strike.BaseDamage >= 9f ? Sfx.WhooshBig : Sfx.Whoosh, fighter.Rig.Bone(BoneId.Chest).position);

        void IFighterMotionListener.FighterAppeared(FighterCombat fighter, Vector3 point)
        {
            MatchManager match = MatchManager.Current;
            if (match != null && match.Phase == MatchPhase.Fighting) Play(Sfx.Respawn, point);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            instance = null;
            quitting = false;
        }
    }
}
