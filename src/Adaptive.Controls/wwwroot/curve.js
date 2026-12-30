/* Served at _content/Adaptive.Controls/curve.js: dragging in the graph with handles. */
window.adaptiveCurve = window.adaptiveCurve || (function () {
	'use strict';

	const REACH = 24;
	const KEYS = ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'PageUp', 'PageDown', 'Home', 'End'];
	const watched = new WeakMap();

	function centreOf(element) {
		const box = element.getBoundingClientRect();

		return { x: box.left + box.width / 2, y: box.top + box.height / 2 };
	}

	// Handles that lie close cover each other, so the nearest is taken and not the uppermost.
	function nearest(plot, event) {
		let found = null;
		let best = REACH;

		for (const handle of plot.querySelectorAll('[data-handle]')) {
			const centre = centreOf(handle);
			const away = Math.hypot(centre.x - event.clientX, centre.y - event.clientY);

			if (away <= best) {
				best = away;
				found = handle;
			}
		}

		return found;
	}

	function watch(plot, owner) {
		if (!plot || watched.has(plot)) {
			return;
		}

		let drag = null;
		let running = false;
		let waiting = null;

		// One call at a time, and the newest place takes the waiting one's: sent as they come, sixty a second
		// would queue on the connection and the handle would follow seconds behind.
		function send(place) {
			if (running) {
				waiting = place;
				return;
			}

			running = true;

			owner.invokeMethodAsync('DragTo', place.id, place.across, place.up)
				.catch(function () {
					// The connection or the graph is gone, and so is what waited for it.
					waiting = null;
				})
				.finally(function () {
					const next = waiting;

					running = false;
					waiting = null;

					if (next) {
						send(next);
					}
				});
		}

		function down(event) {
			if (drag || event.button !== 0) {
				return;
			}

			const handle = nearest(plot, event);

			if (!handle) {
				return;
			}

			const centre = centreOf(handle);

			// The distance to the centre is kept, so that taking hold moves nothing.
			drag = {
				pointer: event.pointerId,
				handle: handle,
				id: handle.dataset.handle,
				x: event.clientX - centre.x,
				y: event.clientY - centre.y,
				fromX: event.clientX,
				fromY: event.clientY,
				moved: false
			};

			handle.setAttribute('data-held', '');
			handle.focus({ preventScroll: true });

			try {
				plot.setPointerCapture(event.pointerId);
			} catch (error) {
				// The pointer is already up again; the drag ends at once.
			}
		}

		function move(event) {
			if (!drag || event.pointerId !== drag.pointer) {
				return;
			}

			drag.moved = drag.moved || event.clientX !== drag.fromX || event.clientY !== drag.fromY;

			const box = plot.getBoundingClientRect();

			// Without a size, as in a closed fold, every place would be the corner.
			if (!drag.moved || !(box.width > 0) || !(box.height > 0)) {
				return;
			}

			send({
				id: drag.id,
				across: Math.min(1, Math.max(0, (event.clientX - drag.x - box.left) / box.width)),
				up: Math.min(1, Math.max(0, 1 - (event.clientY - drag.y - box.top) / box.height))
			});
		}

		function end(event) {
			if (drag && event.pointerId === drag.pointer) {
				drag.handle.removeAttribute('data-held');
				drag = null;
			}
		}

		function up(event) {
			move(event);
			end(event);
		}

		// The press has already given the nearest handle the focus; the browser would give it to the uppermost.
		function press(event) {
			if (event.button === 0 && event.target.closest('[data-handle]')) {
				event.preventDefault();
			}
		}

		// The page would scroll as well.
		function key(event) {
			if (KEYS.includes(event.key) && !event.ctrlKey && !event.altKey && !event.metaKey && event.target.closest('[data-handle]')) {
				event.preventDefault();
			}
		}

		const listeners = {
			pointerdown: down,
			pointermove: move,
			pointerup: up,
			pointercancel: end,
			lostpointercapture: end,
			mousedown: press,
			keydown: key
		};

		for (const [name, listener] of Object.entries(listeners)) {
			plot.addEventListener(name, listener);
		}

		watched.set(plot, function () {
			waiting = null;

			for (const [name, listener] of Object.entries(listeners)) {
				plot.removeEventListener(name, listener);
			}
		});
	}

	function release(plot) {
		if (plot && watched.has(plot)) {
			watched.get(plot)();
			watched.delete(plot);
		}
	}

	return { watch: watch, release: release };
})();
