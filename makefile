# BobDIL development targets. They run the same commands as CI
# (.github/workflows/ci.yml), so a green `make ci` here means the same checks
# pass there. `make help` lists them.

PYTHON ?= python3
NATIVE_BUILD := build/native
# The import, campus and replay tests read BobSim's lap course files. CI checks
# out the BobSim commit that ci.yml pins. A clone at another commit can fail.
BOBSIM_ROOT ?= ../BobSim

.PHONY: help native test-native check-tools test-tools ci clean clean-unity

help:
	@printf '%s\n' \
		'BobDIL targets:' \
		'' \
		'  make native        Build the FMI host library in $(NATIVE_BUILD) (cmake, Linux x86-64)' \
		'  make test-native   native, then the FMI boundary tests (needs cc)' \
		'  make check-tools   Compile every script and check tracked files for binaries and local paths' \
		'  make test-tools    Track, visual, campus and replay tests (numpy, scipy, PyYAML)' \
		'                     BOBSIM_ROOT=../BobSim by default' \
		'  make ci            test-native, check-tools and test-tools' \
		'' \
		'  make clean         Remove build/ (native, player and check output) and Python caches' \
		'  make clean-unity   Remove the Unity caches. Unity imports every asset again on next open'

native:
	cmake -S native -B $(NATIVE_BUILD) -DCMAKE_BUILD_TYPE=Release
	cmake --build $(NATIVE_BUILD)

test-native: native
	$(PYTHON) -m unittest discover -s tests -p test_boundary.py -v

check-tools:
	$(PYTHON) -m compileall -q tools tests
	$(PYTHON) tools/check_sources.py
	$(PYTHON) tools/prepare_fmu.py --help >/dev/null
	$(PYTHON) tools/smoke_test.py --help >/dev/null

test-tools:
	BOBSIM_ROOT="$(BOBSIM_ROOT)" $(PYTHON) -m unittest discover -s tests -p 'test_*_import.py' -v
	BOBSIM_ROOT="$(BOBSIM_ROOT)" $(PYTHON) -m unittest discover -s tests -p test_campus.py -v
	BOBSIM_ROOT="$(BOBSIM_ROOT)" $(PYTHON) -m unittest discover -s tests -p test_replay.py -v

ci: test-native check-tools test-tools

# build/ holds only generated output, the Unity player build included. The
# plugin that `cmake --install` copies under Assets/Plugins stays, so the
# Unity project still opens.
clean:
	rm -rf build .pytest_cache
	find tools tests -name __pycache__ -type d -prune -exec rm -rf {} +

# Unity makes these again, but a full import of the project takes minutes.
# UserSettings stays, because it holds your editor layout.
clean-unity:
	rm -rf Library Temp Logs Obj obj
