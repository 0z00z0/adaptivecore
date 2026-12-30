/*
	Served at _content/Adaptive.Controls/adaptive-panel.js, deferred: closing a panel, arrow keys in a group, and the
	browser's own dialog. It goes by markup alone, so a redraw needs no new hookup.

	data-panel          on the element holding a button with aria-expanded and the panel it opens. The button is pressed
	                    rather than the panel hidden, so the component stays the only owner of the open state.
	data-arrows="row"   on a group of buttons: the arrows, Home and End move the focus, and Tab stops in the group once.
	data-arrows="list"  the same up and down, with a search field above, in the group or in the same data-panel.
	data-cancel         on the button in a <dialog> that Escape and a press outside press.
*/
(function () {
	'use strict';

	if (window.adaptivePanel) {
		return;
	}

	var SEARCH = 'input[type="search"]';
	var MEMBERS = 'button, a[href], input[type="checkbox"], [tabindex]';
	var TYPED_IN = 'input:not([type="checkbox"]), textarea, select, [contenteditable]';
	var STEPS = {
		row: { ArrowLeft: -1, ArrowUp: -1, ArrowRight: 1, ArrowDown: 1 },
		list: { ArrowUp: -1, ArrowDown: 1 }
	};

	// A button pressed from here is a click like any other, and would come back to the listener below.
	var pressing = false;
	var startedOutside = null;

	function press(button) {
		pressing = true;
		try {
			button.click();
		} finally {
			pressing = false;
		}
	}

	function topDialog() {
		var open = document.querySelectorAll('dialog:modal');
		return open.length ? open[open.length - 1] : null;
	}

	function buttonOf(panel) {
		var buttons = panel.querySelectorAll('[aria-expanded]');
		for (var i = 0; i < buttons.length; i++) {
			if (buttons[i].closest('[data-panel]') === panel) {
				return buttons[i];
			}
		}
		return null;
	}

	// Innermost first: a panel inside another comes after it in the document.
	function openPanels() {
		var open = [];
		document.querySelectorAll('[data-panel]').forEach(function (panel) {
			var button = buttonOf(panel);
			if (button && button.getAttribute('aria-expanded') === 'true') {
				open.unshift({ element: panel, button: button });
			}
		});
		return open;
	}

	function close(panel) {
		press(panel.button);
		// Closed from now on, so a second press before the redraw lands does not open it again.
		panel.button.setAttribute('aria-expanded', 'false');
	}

	function cancel(dialog) {
		var button = dialog.querySelector('[data-cancel]');
		if (button) {
			press(button);
		}
		return button !== null;
	}

	function isOutside(dialog, event) {
		var box = dialog.getBoundingClientRect();
		return event.target === dialog
			&& (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom);
	}

	// Text marked from inside the dialog and let go outside it is no press outside.
	document.addEventListener('pointerdown', function (event) {
		var dialog = topDialog();
		startedOutside = dialog && isOutside(dialog, event) ? dialog : null;
	}, true);

	// Capture phase: one panel closes before the next opens.
	document.addEventListener('click', function (event) {
		if (pressing || !(event.target instanceof Node)) {
			return;
		}

		var closed = false;
		openPanels().forEach(function (panel) {
			if (!panel.element.contains(event.target)) {
				close(panel);
				closed = true;
			}
		});

		var dialog = topDialog();
		if (!closed && dialog && startedOutside === dialog && isOutside(dialog, event)) {
			cancel(dialog);
		}
	}, true);

	// Escape closes the browser's own open list, and nothing around it.
	function isInOpenList(target) {
		var select = target.closest('select');
		return select !== null && CSS.supports('selector(:open)') && select.matches(':open');
	}

	function escape(event) {
		if (isInOpenList(event.target)) {
			return;
		}

		var dialog = topDialog();
		var panel = openPanels().find(function (open) {
			return !dialog || dialog.contains(open.element);
		});

		if (panel) {
			close(panel);
			panel.button.focus();
		} else if (!dialog || !cancel(dialog)) {
			return;
		}

		event.preventDefault();
		event.stopPropagation();
	}

	// Closing by other means than the key, such as a phone's back gesture.
	document.addEventListener('cancel', function (event) {
		if (event.target instanceof HTMLDialogElement && cancel(event.target)) {
			event.preventDefault();
		}
	}, true);

	function searchOf(group) {
		var panel = group.closest('[data-panel]');
		return group.querySelector(SEARCH) || (panel && panel.querySelector(SEARCH));
	}

	function groupOf(target) {
		var group = target.closest('[data-arrows]');
		if (group || !target.matches(SEARCH)) {
			return group;
		}
		var panel = target.closest('[data-panel]');
		return panel && panel.querySelector('[data-arrows="list"]');
	}

	// A panel inside the group, such as help, is a stop of its own.
	function membersOf(group) {
		var panel = group.closest('[data-panel]');
		return Array.prototype.filter.call(group.querySelectorAll(MEMBERS), function (member) {
			return member.closest('[data-arrows]') === group
				&& member.closest('[data-panel]') === panel
				&& !member.matches(':disabled')
				&& member.getClientRects().length > 0;
		});
	}

	function move(event) {
		var group = groupOf(event.target);
		if (!group) {
			return;
		}

		var isList = group.getAttribute('data-arrows') === 'list';
		var step = STEPS[isList ? 'list' : 'row'][event.key];
		var search = isList ? searchOf(group) : null;
		var members = membersOf(group);
		var next;

		if (event.target === search) {
			next = event.key === 'ArrowDown' ? members[0] : null;
		} else {
			var at = members.indexOf(event.target);
			if (at < 0 || event.target.matches(TYPED_IN)) {
				return;
			}
			if (event.key === 'Home') {
				next = members[0];
			} else if (event.key === 'End') {
				next = members[members.length - 1];
			} else if (step) {
				next = members[at + step] || (step < 0 && search) || event.target;
			}
		}

		if (next) {
			event.preventDefault();
			next.focus();
		}
	}

	document.addEventListener('keydown', function (event) {
		if (event.isComposing || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey || !(event.target instanceof Element)) {
			return;
		}
		if (event.key === 'Escape') {
			escape(event);
		} else {
			move(event);
		}
	}, true);

	// The one member of a row that Tab stops at: the focused one, else the chosen one, else the first.
	function setStop(group, focused) {
		var members = membersOf(group);
		var stop = focused || members.find(function (member) {
			return member.matches('[aria-pressed="true"], [aria-checked="true"], [aria-current]:not([aria-current="false"])');
		}) || members[0];
		members.forEach(function (member) {
			member.setAttribute('tabindex', member === stop ? '0' : '-1');
		});
	}

	function rowOf(target) {
		var group = target instanceof Element ? target.closest('[data-arrows="row"]') : null;
		return group && membersOf(group).indexOf(target) >= 0 ? group : null;
	}

	document.addEventListener('focusin', function (event) {
		var group = rowOf(event.target);
		if (group) {
			setStop(group, event.target);
		}
	});

	document.addEventListener('focusout', function (event) {
		var group = rowOf(event.target);
		if (group && !group.contains(event.relatedTarget)) {
			setStop(group, null);
		}
	});

	window.adaptivePanel = {
		// The browser keeps the focus inside, and gives it back when the dialog closes.
		showDialog: function (element) {
			if (element && !element.open) {
				element.showModal();
			}
		},
		closeDialog: function (element) {
			if (element && element.open) {
				element.close();
			}
		}
	};
})();
