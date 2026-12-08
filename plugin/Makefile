.SUFFIXES:

ifeq ($(strip $(DEVKITARM)),)
$(error "Please set DEVKITARM in your environment. export DEVKITARM=<path to>devkitARM")
endif

# Recursive make must receive the devkit paths even when they were passed on
# the command line (some MSYS shells do not forward the whole environment).
export DEVKITPRO
export DEVKITARM

TOPDIR      ?= $(CURDIR)
include $(DEVKITARM)/3ds_rules

TARGET      := default
PLGINFO     := discord-presence.plgInfo
THREEGXTOOL ?= 3gxtool

BUILD       := Build
INCLUDES    := includes
LIBDIRS     := $(CTRULIB)
SOURCES     := sources

ARCH        := -march=armv6k -mlittle-endian -mtune=mpcore -mfloat-abi=hard -mtp=soft

CFLAGS      := -Os -mword-relocations \
               -fomit-frame-pointer -ffunction-sections -fdata-sections \
               -fno-strict-aliasing -std=gnu11 $(ARCH)

CFLAGS      += $(INCLUDE) -D__3DS__

ASFLAGS     := $(ARCH)
LDFLAGS     := -T $(TOPDIR)/3ds.ld $(ARCH) -Os -Wl,-Map,$(notdir $*.map),--gc-sections

LIBS        := -lctru

ifneq ($(BUILD),$(notdir $(CURDIR)))

export OUTPUT   := $(CURDIR)/$(TARGET)
export TOPDIR   := $(CURDIR)
export VPATH    := $(foreach dir,$(SOURCES),$(CURDIR)/$(dir)) \
                   $(foreach dir,$(DATA),$(CURDIR)/$(dir))

export DEPSDIR  := $(CURDIR)/$(BUILD)

CFILES          := main.c plgldr.c
SFILES          := bootloader.s csvc.s

export LD       := $(CC)
export OFILES   := $(CFILES:.c=.o) $(SFILES:.s=.o)
export INCLUDE  := $(foreach dir,$(INCLUDES),-I $(CURDIR)/$(dir)) \
                   $(foreach dir,$(LIBDIRS),-I $(dir)/include) \
                   -I $(CURDIR)/$(BUILD)

export LIBPATHS := $(foreach dir,$(LIBDIRS),-L $(dir)/lib)

.PHONY: $(BUILD) clean all

all: $(BUILD)

$(BUILD):
	@[ -d $@ ] || mkdir -p $@
	@$(MAKE) --no-print-directory -C $(BUILD) -f $(CURDIR)/Makefile \
		DEVKITPRO=$(DEVKITPRO) DEVKITARM=$(DEVKITARM) \
		OUTPUT="$(OUTPUT)" TOPDIR="$(TOPDIR)" VPATH="$(VPATH)" \
		DEPSDIR="$(DEPSDIR)" OFILES="$(OFILES)" INCLUDE="$(INCLUDE)" \
		LIBPATHS="$(LIBPATHS)" CC="$(CC)" LD="$(LD)" \
		PLGINFO="$(PLGINFO)" THREEGXTOOL="$(THREEGXTOOL)"

clean:
	@echo clean ...
	@rm -fr $(BUILD) $(OUTPUT).3gx $(OUTPUT).elf

re: clean all

else

DEPENDS := $(OFILES:.o=.d)

$(OUTPUT).3gx : $(OFILES)

%.3gx: %.elf
	@echo creating $(notdir $@)
	@command -v $(THREEGXTOOL) >/dev/null 2>&1 || { echo "Error: $(THREEGXTOOL) not found in PATH. Set THREEGXTOOL=/path/to/3gxtool"; exit 1; }
	@$(THREEGXTOOL) $(OUTPUT).elf $(TOPDIR)/$(PLGINFO) $@

-include $(DEPENDS)

endif
