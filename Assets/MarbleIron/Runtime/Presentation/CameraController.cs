using System;
using MarbleIron.Sim.Terrain;
using UnityEngine;

namespace MarbleIron.Presentation
{
    /// <summary>
    /// Work package 1.2: the player's camera. Four preset views a quarter-turn apart (D5) with a short
    /// animated turn; drag to pan; pinch or the mouse wheel to zoom about the fingers or cursor.
    /// Panning keeps the ground under the finger under the finger, and the view stays on the map.
    /// A press only becomes a drag after it moves a little, so taps and clicks stay free for selection
    /// and placement (1.4). Desktop: left, right or middle drag, wheel, WASD/arrows, Q/E to turn, +/- to zoom.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraController : MonoBehaviour
    {
        [Tooltip("Closest zoom: orthographic half-height in world units.")]
        [SerializeField] private float minSize = 3f;
        [Tooltip("Seconds for a quarter turn. 0 snaps instantly.")]
        [SerializeField] private float turnSeconds = 0.3f;
        [Tooltip("How far a finger or cursor must move, in density-independent pixels, before a press becomes a drag.")]
        [SerializeField] private float dragThresholdDp = 10f;
        [Tooltip("Keyboard pan speed, in screen heights per second.")]
        [SerializeField] private float keyPanSpeed = 0.9f;
        [Tooltip("Size multiplier per wheel notch or +/- press.")]
        [SerializeField] private float zoomStep = 1.15f;
        [Tooltip("Widest zoom shows about this many tiles across (D29), so a phone never draws the whole 512×512 map at once. PROVISIONAL until the phone benchmark.")]
        [SerializeField] private int maxViewTiles = 192;

        private Camera _cam;
        private TerrainMap _map;
        private Vector3 _focus;
        private float _size = 18f;
        private float _yaw = IsoCamera.YawForView(0), _turnFrom, _turnTo, _turnT = 1f;
        private int _view;

        private bool _mouseDown, _mouseDragging, _touchDragging, _touchBlocked, _touchMulti;
        private int _mouseButton;
        private Vector2 _pressPos, _mousePrev;

        /// <summary>
        /// A click or tap that did not become a drag or pinch, and did not start on an on-screen control.
        /// Screen position (pixels, origin bottom left) and mouse button (0 left, 1 right, 2 middle; touch is 0).
        /// This is how selection and placement (1.4) get their input without fighting the camera.
        /// </summary>
        public event Action<Vector2, int> Tapped;

        /// <summary>
        /// False while a tool owns the left button and the one-finger drag (the zoning brush): then those
        /// don't pan, and right/middle drag, two-finger pan and pinch, the wheel and the keys still move the camera.
        /// </summary>
        public bool LeftDragPans { get; set; } = true;

        /// <summary>Current preset view, 0–3.</summary>
        public int View => _view;
        /// <summary>The world point at the centre of the screen.</summary>
        public Vector3 Focus => _focus;
        public float Size => _size;
        public bool Turning => _turnT < 1f;
        /// <summary>True while a drag or pinch is in progress.</summary>
        public bool Gesturing => _mouseDragging || _touchDragging;
        public float MinSize => minSize;
        /// <summary>Widest zoom: the whole map, or <see cref="MaxViewTiles"/> across on bigger maps.</summary>
        public float MaxSize => _map != null
            ? Mathf.Max(minSize, IsoCamera.FitMapSize(Mathf.Min(Mathf.Max(_map.Width, _map.Height), maxViewTiles), Cam.aspect))
            : 500f;
        public int MaxViewTiles => maxViewTiles;

        private Camera Cam => _cam != null ? _cam : (_cam = GetComponent<Camera>());

        // ---- Commands (also used by tests and the overlay) ----

        public void SetMap(TerrainMap map)
        {
            _map = map;
            Clamp();
            Apply();
        }

        /// <summary>Centres the view on <paramref name="target"/> at the given zoom, keeping the current heading.</summary>
        public void JumpTo(Vector3 target, float size)
        {
            _focus = target;
            _size = size;
            Clamp();
            Apply();
        }

        /// <summary>Turns by <paramref name="steps"/> quarter-turns (negative turns the other way) about the ground at the screen centre.</summary>
        public void Turn(int steps, bool animate = true)
        {
            if (steps == 0) return;
            RefocusOnGround();
            _view = (((_view + steps) % IsoCamera.ViewCount) + IsoCamera.ViewCount) % IsoCamera.ViewCount;
            _turnFrom = _yaw;
            _turnTo = _yaw + Mathf.DeltaAngle(_yaw, IsoCamera.YawForView(_view));
            if (steps % IsoCamera.ViewCount == 2 || steps % IsoCamera.ViewCount == -2)
                _turnTo = _yaw + 180f * Mathf.Sign(steps);
            _turnT = 0f;
            if (!animate || turnSeconds <= 0f) FinishTurn();
            Apply();
        }

        /// <summary>Zooms by <paramref name="factor"/> (above 1 zooms out), keeping the ground under the viewport point still.</summary>
        public void ZoomAbout(float factor, Vector2 viewport)
        {
            bool anchored = ViewportToGround(viewport, out var before);
            _size *= factor;
            ClampSize();
            Apply();
            if (anchored && ViewportToGround(viewport, out var after)) _focus += before - after;
            Clamp();
            Apply();
        }

        /// <summary>Moves the view so the ground under <paramref name="fromViewport"/> ends up under <paramref name="toViewport"/>.</summary>
        public void Pan(Vector2 fromViewport, Vector2 toViewport)
        {
            if (!ViewportToGround(fromViewport, out var a) || !ViewportToGround(toViewport, out var b)) return;
            _focus += a - b;
            Clamp();
            Apply();
        }

        /// <summary>The point on the horizontal plane through the focus under a viewport position (0–1 on both axes).</summary>
        public bool ViewportToGround(Vector2 viewport, out Vector3 point)
        {
            var ray = Cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            var plane = new Plane(Vector3.up, new Vector3(0f, _focus.y, 0f));
            if (plane.Raycast(ray, out float t)) { point = ray.GetPoint(t); return true; }
            point = default;
            return false;
        }

        /// <summary>
        /// Slides the focus along the view's centre line to the ground there, so turns pivot on the visible
        /// ground rather than on a point inside a hill. The picture does not move.
        /// </summary>
        public void RefocusOnGround()
        {
            if (_map == null) return;
            Apply();
            var fwd = Cam.transform.forward;
            if (fwd.y > -0.01f) return;
            Vector3 origin = _focus, p = _focus;
            for (int i = 0; i < 6; i++)
            {
                float t = (GroundHeight(p.x, p.z) - origin.y) / fwd.y;
                p = origin + fwd * t;
            }
            _focus = p;
            Clamp();
            Apply();
        }

        // ---- Frame loop ----

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (Turning)
            {
                _turnT = Mathf.Min(1f, _turnT + dt / turnSeconds);
                float s = _turnT * _turnT * (3f - 2f * _turnT);
                _yaw = Mathf.Lerp(_turnFrom, _turnTo, s);
                if (_turnT >= 1f) FinishTurn();
            }
            HandleTouches();
            if (Input.touchCount == 0) HandleMouse();
            HandleKeys(dt);
            ClampSize();   // the screen's aspect (and so the widest zoom) can change on device rotation
            Apply();
        }

        private float DragThreshold => dragThresholdDp * Mathf.Max(1f, Screen.dpi / 160f);

        private Vector2 ToViewport(Vector2 screen) => Cam.ScreenToViewportPoint(screen);

        private void HandleTouches()
        {
            int n = Input.touchCount;
            if (n == 0)
            {
                if (_touchDragging) RefocusOnGround();
                _touchDragging = false;
                _touchBlocked = false;
                _touchMulti = false;
                return;
            }
            if (!_touchDragging)
                for (int i = 0; i < n; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began && PointerBlock.Contains(t.position)) _touchBlocked = true;
                }
            if (_touchBlocked) return;

            if (n == 1)
            {
                if (!LeftDragPans && !_touchMulti) return;   // the tool has the finger
                var t = Input.GetTouch(0);
                if (t.phase == TouchPhase.Began) { _pressPos = t.position; return; }
                if (t.phase == TouchPhase.Ended && !_touchDragging && !_touchMulti)
                {
                    if ((t.position - _pressPos).magnitude < DragThreshold) Tapped?.Invoke(t.position, 0);
                    return;
                }
                if (!_touchDragging)
                {
                    if ((t.position - _pressPos).magnitude < DragThreshold) return;
                    _touchDragging = true;
                    Pan(ToViewport(_pressPos), ToViewport(t.position));   // catch up from the press point: no lag
                    return;
                }
                if (t.deltaPosition != Vector2.zero) Pan(ToViewport(t.position - t.deltaPosition), ToViewport(t.position));
                return;
            }

            // Two or more fingers: pinch zooms about the midpoint and moving the midpoint pans.
            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            _touchDragging = true;
            _touchMulti = true;
            if (a.phase == TouchPhase.Began || b.phase == TouchPhase.Began) return;
            Vector2 pa = a.position - a.deltaPosition, pb = b.position - b.deltaPosition;
            float before = (pa - pb).magnitude, after = (a.position - b.position).magnitude;
            Vector2 midBefore = (pa + pb) * 0.5f, midAfter = (a.position + b.position) * 0.5f;
            if (before > 1f && after > 1f) ZoomAbout(before / after, ToViewport(midBefore));
            Pan(ToViewport(midBefore), ToViewport(midAfter));
        }

        private void HandleMouse()
        {
            if (!Input.mousePresent) return;
            Vector2 pos = Input.mousePosition;
            bool onScreen = pos.x >= 0 && pos.y >= 0 && pos.x <= Screen.width && pos.y <= Screen.height;

            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && onScreen && !PointerBlock.Contains(pos))
                ZoomAbout(Mathf.Pow(zoomStep, -wheel), ToViewport(pos));

            if (!_mouseDown)
                for (int button = 0; button < 3; button++)
                    if (Input.GetMouseButtonDown(button) && onScreen && !PointerBlock.Contains(pos))
                    {
                        _mouseDown = true;
                        _mouseButton = button;
                        _pressPos = _mousePrev = pos;
                        _mouseDragging = false;
                        break;
                    }
            if (!_mouseDown) return;

            if (!Input.GetMouseButton(_mouseButton))
            {
                if (_mouseDragging) RefocusOnGround();
                else Tapped?.Invoke(pos, _mouseButton);
                _mouseDown = false;
                _mouseDragging = false;
                return;
            }
            // Right and middle buttons only pan, so they start at once; the left button waits for the threshold.
            if (!_mouseDragging && (_mouseButton != 0 || (LeftDragPans && (pos - _pressPos).magnitude >= DragThreshold)))
                _mouseDragging = true;
            if (_mouseDragging)
            {
                if (pos != _mousePrev) Pan(ToViewport(_mousePrev), ToViewport(pos));
                _mousePrev = pos;
            }
        }

        private void HandleKeys(float dt)
        {
            if (Input.GetKeyDown(KeyCode.Q)) Turn(-1);
            if (Input.GetKeyDown(KeyCode.E)) Turn(1);
            var centre = new Vector2(0.5f, 0.5f);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) ZoomAbout(1f / zoomStep, centre);
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) ZoomAbout(zoomStep, centre);

            float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                    - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            float y = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                    - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            if (x == 0f && y == 0f) return;
            var move = new Vector2(x / Mathf.Max(0.1f, Cam.aspect), y).normalized * keyPanSpeed * dt;
            Pan(centre, centre - move);
        }

        // ---- Helpers ----

        private void FinishTurn()
        {
            _turnT = 1f;
            _yaw = IsoCamera.YawForView(_view);
        }

        private float GroundHeight(float x, float z)
        {
            if (_map == null) return 0f;
            int tx = Mathf.Clamp(Mathf.FloorToInt(x), 0, _map.Width - 1);
            int tz = Mathf.Clamp(Mathf.FloorToInt(z), 0, _map.Height - 1);
            return TerrainMeshBuilder.TileCentre(_map, tx, tz).y;
        }

        private void ClampSize() => _size = Mathf.Clamp(_size, minSize, MaxSize);

        private void Clamp()
        {
            ClampSize();
            if (_map == null) return;
            _focus.x = Mathf.Clamp(_focus.x, 0f, _map.Width);
            _focus.z = Mathf.Clamp(_focus.z, 0f, _map.Height);
        }

        private void Apply() => IsoCamera.Place(Cam, _focus, _size, _yaw);
    }
}
