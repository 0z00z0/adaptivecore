/* Served at _content/Adaptive.Controls/preset-slider.js: the readout of a dragged rail, the fine handle a hold raises,
   and the keys of a field that is typed in. Without pointer events, or drawn before this loads, a rail keeps the coarse behaviour. */
window.adaptivePresetSlider = (function () {
	'use strict';

	// ---- 1. live readout ----

	function readoutsFor(input) {
		var raw = input.getAttribute('data-psl-readouts');

		if (!raw) {
			return null;
		}

		try {
			return JSON.parse(raw);
		} catch (error) {
			return null;
		}
	}

	// Into the text node that is there: a new one would be unknown to Blazor, whose later texts would not be seen.
	function write(element, text) {
		var node = element.firstChild;

		if (node && node.nodeType === Node.TEXT_NODE) {
			node.nodeValue = text;
		} else {
			element.textContent = text;
		}
	}

	function applyReadout(input, readout) {
		var host = input.closest('.psl');

		if (!host) {
			return;
		}

		var borrowGroup = host.querySelector('.psl-borrow-group');
		var valueGroup = host.querySelector('.psl-value-group');
		var custom = host.querySelector('.psl-custom');

		if (borrowGroup) {
			borrowGroup.hidden = !readout.d;
		}

		if (valueGroup) {
			valueGroup.hidden = !!readout.d;
		}

		var target = host.querySelector(readout.d ? '.psl-borrowed' : '.psl-value');

		if (target) {
			write(target, readout.t);
		}

		if (custom) {
			custom.hidden = !readout.c;
		}

		host.classList.toggle('psl-default', !!readout.d);
	}

	// Delegated on document, not attached per rail: a Blazor Server re-render can replace the input node
	// (e.g. after the coarse value commits), and delegation needs no re-attaching when that happens.
	document.addEventListener('input', function (event) {
		var input = event.target;

		if (!input || !input.classList || !input.classList.contains('psl-range')) {
			return;
		}

		var readouts = readoutsFor(input);

		if (!readouts) {
			return;
		}

		var readout = readouts[parseInt(input.value, 10)];

		if (readout) {
			applyReadout(input, readout);
		}
	}, true);

	// ---- 2. the fine handle ----

	var HOLD_MS = 450;
	var MOVE_TOLERANCE_PX = 6;

	// Every 3px of satellite drag is one step; a chosen feel, not a derived number, adjustable here
	// alone. Thumb width must match --psl-thumb in controls.css, since a native range thumb's screen position cannot
	// otherwise be read back from the DOM.
	var PX_PER_STEP = 3;
	var THUMB_WIDTH_PX = 22;

	var watched = new WeakMap();

	function thumbCenterX(input) {
		var rect = input.getBoundingClientRect();
		var min = parseFloat(input.min) || 0;
		var max = parseFloat(input.max) || 0;
		var value = parseFloat(input.value) || 0;
		var fraction = max > min ? (value - min) / (max - min) : 0;
		var usable = Math.max(rect.width - THUMB_WIDTH_PX, 0);

		return rect.left + (THUMB_WIDTH_PX / 2) + (fraction * usable);
	}

	function watchFine(input, satellite, owner) {
		if (!input || !satellite || !owner || watched.has(input)) {
			return;
		}

		var line = input.closest('.psl-line');
		var readout = satellite.querySelector('.psl-raw');
		var holdTimer = null;
		var waiting = false;
		var armed = false;
		var pointerId = null;
		var downX = 0;
		var downY = 0;
		var lastSteps = 0;
		var fine = null;
		var inFlight = false;
		var pendingSteps = 0;

		function clearHold() {
			if (holdTimer !== null) {
				clearTimeout(holdTimer);
				holdTimer = null;
			}
		}

		function flushNudge() {
			if (inFlight || pendingSteps === 0) {
				return;
			}

			var steps = pendingSteps;
			pendingSteps = 0;
			inFlight = true;

			owner.invokeMethodAsync('NudgeFine', steps)
				.catch(function () {
					// The circuit went away, or the component was disposed mid-gesture; nothing left to nudge.
				})
				.finally(function () {
					inFlight = false;
					flushNudge();
				});
		}

		function positionSatellite(clientX) {
			if (!line) {
				return;
			}

			var box = line.getBoundingClientRect();
			var x = Math.min(Math.max(clientX, box.left), box.right) - box.left;

			satellite.style.left = x + 'px';
		}

		// Written here, not waited for from the server: a step is the smallest thing this handle can
		// do, and a text that arrives a round trip after the finger moved cannot show which one it did.
		function showStep(steps) {
			if (readout && fine && fine.texts.length > 0) {
				var at = fine.step + steps - fine.first;

				write(readout, fine.texts[Math.min(fine.texts.length - 1, Math.max(0, at))]);
			}
		}

		function reveal() {
			armed = true;
			lastSteps = 0;
			fine = null;

			positionSatellite(thumbCenterX(input));
			satellite.hidden = false;

			try {
				satellite.setPointerCapture(pointerId);
			} catch (error) {
				// No capture available: the satellite still tracks the pointer while it stays over the rail.
			}

			owner.invokeMethodAsync('BeginFine')
				.then(function (answer) {
					// Not while a later gesture is running: a slow answer to a hold already released would
					// otherwise relabel the next one.
					if (armed && answer) {
						fine = answer;
						showStep(lastSteps);
					}
				})
				.catch(function () { });
		}

		function dismiss(id) {
			armed = false;
			waiting = false;
			fine = null;

			satellite.hidden = true;

			owner.invokeMethodAsync('EndFine').catch(function () { });

			try {
				satellite.releasePointerCapture(id);
			} catch (error) {
				// Already released, or never captured.
			}

			pointerId = null;
		}

		function onDown(event) {
			// Primary button (or touch) only; a right-click is a context menu, not a hold.
			if (typeof event.button === 'number' && event.button !== 0) {
				return;
			}

			if (armed || waiting) {
				return;
			}

			// The server says whether a fine handle means anything here. It does not while the rail is docked in
			// the default pocket: a nudge gives a number and can never mean "borrow".
			if (!input.hasAttribute('data-psl-fine')) {
				return;
			}

			// A hold only counts on the thumb, as this file's own header says. Without the test, a press anywhere
			// on the rail hands capture to the satellite after 450 ms and the coarse value stops moving for the
			// rest of the gesture, so a slow drag towards the leftmost stop never reaches it.
			if (Math.abs(event.clientX - thumbCenterX(input)) > THUMB_WIDTH_PX / 2) {
				return;
			}

			pointerId = event.pointerId;
			downX = event.clientX;
			downY = event.clientY;
			waiting = true;

			clearHold();
			holdTimer = setTimeout(function () {
				holdTimer = null;

				if (waiting) {
					reveal();
				}
			}, HOLD_MS);
		}

		// Watched on the input itself, before the hold completes: a real drag or an early release cancels the
		// timer so the rail keeps its ordinary behaviour.
		function onEarlyMove(event) {
			if (!waiting || event.pointerId !== pointerId) {
				return;
			}

			var dx = Math.abs(event.clientX - downX);
			var dy = Math.abs(event.clientY - downY);

			if (dx > MOVE_TOLERANCE_PX || dy > MOVE_TOLERANCE_PX) {
				clearHold();
				waiting = false;
			}
		}

		function onEarlyRelease(event) {
			if (event.pointerId !== pointerId) {
				return;
			}

			clearHold();
			waiting = false;
		}

		// Watched on the satellite once it has capture: the input no longer receives move/up for this pointer.
		function onFineMove(event) {
			if (!armed || event.pointerId !== pointerId) {
				return;
			}

			positionSatellite(event.clientX);

			var steps = Math.round((event.clientX - downX) / PX_PER_STEP);

			if (steps !== lastSteps) {
				pendingSteps += steps - lastSteps;
				lastSteps = steps;

				showStep(steps);
				flushNudge();
			}

			event.preventDefault();
		}

		function onFineRelease(event) {
			if (event.pointerId !== pointerId) {
				return;
			}

			dismiss(event.pointerId);
		}

		function onElsewhere(event) {
			if (!armed || event.target === satellite || event.target === input) {
				return;
			}

			dismiss(pointerId);
		}

		input.addEventListener('pointerdown', onDown);
		input.addEventListener('pointermove', onEarlyMove);
		input.addEventListener('pointerup', onEarlyRelease);
		input.addEventListener('pointercancel', onEarlyRelease);
		satellite.addEventListener('pointermove', onFineMove);
		satellite.addEventListener('pointerup', onFineRelease);
		satellite.addEventListener('pointercancel', onFineRelease);
		document.addEventListener('pointerdown', onElsewhere, true);

		watched.set(input, function () {
			clearHold();
			input.removeEventListener('pointerdown', onDown);
			input.removeEventListener('pointermove', onEarlyMove);
			input.removeEventListener('pointerup', onEarlyRelease);
			input.removeEventListener('pointercancel', onEarlyRelease);
			satellite.removeEventListener('pointermove', onFineMove);
			satellite.removeEventListener('pointerup', onFineRelease);
			satellite.removeEventListener('pointercancel', onFineRelease);
			document.removeEventListener('pointerdown', onElsewhere, true);
		});
	}

	function releaseFine(input) {
		var teardown = watched.get(input);

		if (teardown) {
			teardown();
			watched.delete(input);
		}
	}

	return {
		watchFine: watchFine,
		releaseFine: releaseFine
	};
})();

/* A field that is typed in, by markup alone.

	data-was     the page's own text. Escape puts it back, and is then kept from a panel or dialog around the field.
	data-closes  the field stands in place of a button and goes away once answered, so Enter and Escape always answer. */
window.adaptiveField = (function () {
	'use strict';

	// The field Enter went down in, until the browser has given its change or the key is let go.
	var entered = null;

	function fieldOf(event) {
		return event.target instanceof HTMLInputElement && event.target.hasAttribute('data-was') ? event.target : null;
	}

	function answer(field) {
		field.dispatchEvent(new Event('change', { bubbles: true }));
	}

	// On window, which comes before the panels' own Escape on document.
	window.addEventListener('keydown', function (event) {
		var field = fieldOf(event);

		if (!field || event.repeat || event.isComposing) {
			return;
		}

		if (event.key === 'Enter') {
			entered = field;
			return;
		}

		var was = field.getAttribute('data-was');
		var isOpen = field.value !== was || field.getAttribute('aria-invalid') === 'true' || field.hasAttribute('data-closes');

		if (event.key === 'Escape' && isOpen && !field.readOnly) {
			field.value = was;
			answer(field);
			event.preventDefault();
			event.stopImmediatePropagation();
		}
	}, true);

	window.addEventListener('change', function (event) {
		if (event.target === entered) {
			entered = null;
		}
	}, true);

	// The browser gives no change for a text it has given already, so a refused one could not be tried again.
	window.addEventListener('keyup', function (event) {
		if (event.key !== 'Enter' || !entered) {
			return;
		}

		var field = entered;
		entered = null;

		if (field === event.target && (field.getAttribute('aria-invalid') === 'true' || field.hasAttribute('data-closes'))) {
			answer(field);
		}
	}, true);

	window.addEventListener('focusin', function (event) {
		var field = fieldOf(event);

		if (field && field.hasAttribute('data-closes')) {
			field.select();
		}
	});

	return {
		// The field is gone. The focus goes to the button in its place, unless the person has moved it elsewhere.
		giveBack: function (button) {
			if (button && (!document.activeElement || document.activeElement === document.body)) {
				button.focus({ preventScroll: true });
			}
		}
	};
})();
