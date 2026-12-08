.SUFFIXES:

ifeq ($(strip $(DEVKITARM)),)
$(error "Please set DEVKITARM in your environment. export DEVKITARM=<path to>devkitARM")
endif

# Recursive make must receive the devkit paths even when they were passed on
# the command line (some MSYS shells do not forward the whole environment).
export DEVKITPRO
export DEVKITARM

TOPDIR ?= $(CURDIR)
include $(DEVKITARM)/3ds_rules

TARGET      := installer
BUILD       := build
SOURCES     := source
DATA        := data
INCLUDES    := include
NO_SMDH     := 1

APP_TITLE       := 3DS Discord Presence
APP_DESCRIPTION := Installa e configura il plugin Discord Presence per Luma3DS.
APP_AUTHOR      := realeo1704-a11y
APP_PRODUCT_CODE := CTR-P-DPRS
APP_UNIQUE_ID    := 0xF70D2

ARCH        := -march=armv6k -mtune=mpcore -mfloat-abi=hard -mtp=soft

CFLAGS      := -g -Wall -O2 -mword-relocations -ffunction-sections $(ARCH)
CFLAGS      += $(INCLUDE) -D__3DS__
ASFLAGS     := -g $(ARCH)
LDFLAGS     := -specs=3dsx.specs -g $(ARCH) -Wl,-Map,$(notdir $*.map)
LIBS        := -lctru -lm
LIBDIRS     := $(CTRULIB)

ifneq ($(BUILD),$(notdir $(CURDIR)))

export OUTPUT   := $(CURDIR)/$(TARGET)
export TOPDIR   := $(CURDIR)
export VPATH    := $(foreach dir,$(SOURCES),$(CURDIR)/$(dir)) \
                   $(foreach dir,$(DATA),$(CURDIR)/$(dir))

export DEPSDIR  := $(CURDIR)/$(BUILD)

CFILES          := $(foreach dir,$(SOURCES),$(notdir $(wildcard $(dir)/*.c)))
SFILES          := $(foreach dir,$(SOURCES),$(notdir $(wildcard $(dir)/*.s)))
BINFILES        := default.3gx

export LD       := $(CC)
export OFILES   := $(addsuffix .o,$(BINFILES)) $(CFILES:.c=.o) $(SFILES:.s=.o)
export INCLUDE  := $(foreach dir,$(INCLUDES),-I$(CURDIR)/$(dir)) \
                   $(foreach dir,$(LIBDIRS),-I$(dir)/include) \
                   -I$(CURDIR)/$(BUILD)
export LIBPATHS := $(foreach dir,$(LIBDIRS),-L$(dir)/lib)

.PHONY: all clean cia

all: $(BUILD) data/default.3gx
	@$(MAKE) --no-print-directory -C $(BUILD) -f $(CURDIR)/Makefile \
		DEVKITPRO=$(DEVKITPRO) DEVKITARM=$(DEVKITARM) \
		OUTPUT="$(OUTPUT)" TOPDIR="$(TOPDIR)" VPATH="$(VPATH)" \
		DEPSDIR="$(DEPSDIR)" OFILES="$(OFILES)" INCLUDE="$(INCLUDE)" \
		LIBPATHS="$(LIBPATHS)" CC="$(CC)" LD="$(LD)"

$(BUILD):
	@mkdir -p $@

data/default.3gx: ../plugin/default.3gx
	@mkdir -p data
	@cp $< $@

assets/icon.bin: assets/icon.png
	@bannertool makesmdh -s "$(APP_TITLE)" -l "$(APP_DESCRIPTION)" -p "$(APP_AUTHOR)" -i $< -o $@

assets/banner.bin: assets/banner.png assets/silence.wav
	@bannertool makebanner -i $< -a assets/silence.wav -o $@

cia: all assets/icon.bin assets/banner.bin
	@makerom -f cia -o $(OUTPUT).cia -rsf assets/cia.rsf -target t -exefslogo \
		-elf $(OUTPUT).elf -icon assets/icon.bin -banner assets/banner.bin \
		-DAPP_TITLE="$(APP_TITLE)" -DAPP_PRODUCT_CODE="$(APP_PRODUCT_CODE)" \
		-DAPP_UNIQUE_ID="$(APP_UNIQUE_ID)"

clean:
	@echo clean ...
	@rm -fr $(BUILD) $(TARGET).3dsx $(TARGET).elf $(TARGET).cia assets/icon.bin assets/banner.bin data/default.3gx

else

$(OUTPUT).3dsx : $(OUTPUT).elf
$(OUTPUT).elf : $(OFILES)

%.3gx.o %_3gx.h : %.3gx
	@echo $(notdir $<)
	@$(bin2o)

-include $(DEPSDIR)/*.d

endif
