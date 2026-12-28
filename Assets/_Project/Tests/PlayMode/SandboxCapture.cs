using System;
using System.Collections;
using System.IO;
using EncoreOfShadows.Combat;
using EncoreOfShadows.TimeLoop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.Tests
{
    /// <summary>
    /// ENCORE_CAPTURE_DIR 환경변수에 폴더를 주면 연습장의 주요 장면을 PNG로 남깁니다.
    /// 창을 띄우지 않고 셰이더와 연출을 눈으로 확인하기 위한 도구입니다.
    /// </summary>
    [Category("Capture")]
    public sealed class SandboxCapture : SandboxFixture
    {
        private const int WIDTH = 1600;
        private const int HEIGHT = 900;
        private const int SHOT_WAIT_TICKS = 400;

        [UnityTest]
        public IEnumerator CaptureKeyMoments()
        {
            string folder = GetFolder();
            SetField(TimeLoop, "_rewindCooldown", 0f);
            Enemy.gameObject.SetActive(true);
            SetField(Enemy, "_moveSpeed", 0f);
            SetField(Enemy, "_detectionRange", 0f);
            SetField(Enemy, "_maxHealth", 5000f);
            Enemy.Revive();

            Vector2[] approaches =
            {
                new Vector2(-0.55f, 0.85f), new Vector2(1f, 0.12f), new Vector2(0.35f, 1f), new Vector2(0.9f, 0.75f),
            };
            foreach (Vector2 approach in approaches)
            {
                Recorder.BeginLoop(TimeLoop.LoopDuration);
                yield return Approach(approach);
                yield return Ticks(70);
                yield return Rewind();
            }

            // 첫 렌더링은 셰이더와 재질을 준비하는 용도로 버립니다.
            Capture(folder, "0_warmup");
            yield return Ticks(16);
            Capture(folder, "1_echoes_running");
            Input.Move = new Vector2(0.7f, 0.7f);
            Input.Press(CombatButton.Dash);
            yield return Ticks(6);
            Capture(folder, "2_dash_afterimage");

            bool fired = false;
            Ensemble.EnsembleTriggered += _ => fired = true;
            float deadline = Time.time + 3f;
            while (!fired && Time.time < deadline)
            {
                Input.Move = DirectionToEnemy();
                if (Vector3.Distance(Player.transform.position, Enemy.transform.position) < 2.4f)
                {
                    Input.Move = Vector2.zero;
                    Input.Press(CombatButton.Attack);
                }

                yield return null;
            }

            Assert.IsTrue(fired, "앙상블이 터져야 합니다.");
            yield return UnscaledSeconds(0.16f);
            Capture(folder, "3_ensemble");
            Input.Move = Vector2.zero;
            yield return Until(() => Mathf.Approximately(Time.timeScale, 1f), "히트스톱 해제");
            yield return Ticks(30);

            yield return Until(() => TimeLoop.CanRewind, "역행 준비");
            SetField(TimeLoop, "_rewindDuration", 3f);
            Assert.IsTrue(TimeLoop.TryRewind());
            yield return null;
            Capture(folder, "4_rewind_invert");
            var invert = GameObject.Find("FX_RewindInvert").GetComponent<UnityEngine.Rendering.Volume>();
            yield return Until(() => invert.weight <= 0f, "반전이 꺼진 구간");
            Capture(folder, "5_rewind_distortion");
        }

        [UnityTest]
        public IEnumerator CaptureDuel()
        {
            string folder = GetFolder();
            Enemy.transform.position = Player.transform.position + new Vector3(4.6f, 0f, 2.6f);
            Enemy.gameObject.SetActive(true);
            yield return Ticks(4);
            Capture(folder, "0_warmup");

            DeflectableProjectile shot = null;
            for (int i = 0; i < SHOT_WAIT_TICKS && shot == null; i++)
            {
                yield return Ticks(1);
                shot = Object.FindFirstObjectByType<DeflectableProjectile>();
            }

            Assert.IsNotNull(shot, "적이 탄을 쏴야 합니다.");
            yield return Ticks(7);
            Capture(folder, "6_projectile");

            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            yield return Ticks(27);
            Capture(folder, "7_enemy_windup");
            yield return Ticks(8);
            Capture(folder, "8_enemy_slam");

            SetField(Enemy, "_detectionRange", 0f);
            yield return Until(() => Player.State == CombatState.Locomotion && !Enemy.IsThreatening, "대치");
            for (int step = 0; step < 3; step++)
            {
                Input.Press(CombatButton.Attack);
                yield return Until(() => Player.Current.Has(SnapshotFlags.HitboxActive), "베기 판정");
                yield return Ticks(3);
                Capture(folder, $"9_slash{step + 1}");
                yield return Until(() => !Player.Current.Has(SnapshotFlags.HitboxActive), "베기 끝");
            }
        }

        private static string GetFolder()
        {
            string folder = Environment.GetEnvironmentVariable("ENCORE_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder))
            {
                Assert.Ignore("ENCORE_CAPTURE_DIR가 없어 캡처를 건너뜁니다.");
            }

            Directory.CreateDirectory(folder);
            return folder;
        }

        private IEnumerator Approach(Vector2 curve)
        {
            for (int i = 0; i < 24; i++)
            {
                Input.Move = curve;
                yield return Ticks(1);
            }

            for (int i = 0; i < 80 && Vector3.Distance(Player.transform.position, Enemy.transform.position) > 2.2f; i++)
            {
                Input.Move = DirectionToEnemy();
                yield return Ticks(1);
            }

            Input.Move = Vector2.zero;
            for (int i = 0; i < 3; i++)
            {
                Input.Press(CombatButton.Attack);
                yield return Ticks(14);
            }
        }

        private Vector2 DirectionToEnemy()
        {
            Vector3 world = Enemy.transform.position - Player.transform.position;
            world.y = 0f;
            Vector3 local = Quaternion.Euler(0f, -Camera.main.transform.eulerAngles.y, 0f) * world.normalized;
            return new Vector2(local.x, local.z);
        }

        private static IEnumerator UnscaledSeconds(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
        }

        private static void Capture(string folder, string name)
        {
            Camera camera = Camera.main;
            var target = new RenderTexture(WIDTH, HEIGHT, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var image = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, WIDTH, HEIGHT), 0, 0);
            image.Apply();
            camera.targetTexture = null;
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Object.Destroy(target);
            Object.Destroy(image);
        }
    }
}
